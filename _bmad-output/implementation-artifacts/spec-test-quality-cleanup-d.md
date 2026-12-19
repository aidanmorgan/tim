---
title: 'test-quality-cleanup D: the tests ENGINE-ROW-KERNEL changed in its modified files to the test-quality rules; the 24ag exemption clauses deleted'
type: 'refactor'
created: '2026-12-19'
status: 'done'
baseline_revision: '1571fbb9'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad-output/implementation-artifacts/deferred-work.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: ['multiple-goals']
deferred: []
---

# test-quality-cleanup, sub-slice D

Sprint key `test-quality-cleanup` ([scope](deferred-work.md#test-quality-cleanup), the **D** bullet; owner decision 24ag; the owner's instruction of 16 December 2026). Run log: `run-logs/spec-test-quality-cleanup-d.md`. One candidate with one approval, on a parallel lane (worktree `lane-tqc-b`, branch `tqc-d` from `1571fbb9`). The review step is the coordinator's.

<intent-contract>

## Intent

**Problem.** The test methods ENGINE-ROW-KERNEL changed in its modified test files (`1fe05518..9a8ffa2a`) were never audited against the reviewer checklist: they restate production formulas (`ContactKick`, the Motor grant term, `Shot`, the airflow `ShaftBrake`/`JetWork` oracle), read production constants as expectations (`DriveLedger.DriveResidual`, `ContactSlop`, `SpeedClamp`, `SubstepSeconds`, `TargetSpeedFloor`, `LossBound`), carry ULP-justified tolerances and duplicated tests, and lean on row-family reads where outcomes exist. The 24ag exemption clauses that spared ENGINE-ROW-KERNEL from the rules are still in the policy files, and the Linear pusher grant-term case (`epics.md:4617`) has no test.

**Approach.** Delete the exemption clauses and re-run `--bmad-check`. Audit every changed method (three read-only chunk audits) and fix each finding in place: cited literals or relations between observed quantities, tolerances from named defects, deletions only where a named assertion covers the same quantity. Add the Linear pusher case to an existing test as theory rows.

## Boundaries & Constraints

**Always:**
- Every deleted test or row names its covering assertion `file:line` (run log E5 and the chunk hand-backs summarised there).
- Every changed tolerance names its defect, predicted value and correct value, inside half the gap; an undeterminable defect value is said so and the bound is a cited gameplay bound.
- A kept built input states which condition no Run produces.
- Restated cases in `epics.md` and element planning docs that name a deleted, renamed or re-bounded test are updated in this candidate.
- Production changes: deletion of dead code only (`FiniteEnergyBalance.LossBound`, no caller left).
- Parallel lane `engine-drive-source-settlement`: its files untouched, except two both lanes edit: `WorkshopPhysicsLawTests.cs` (D at the slop-band, overshoot, zero-moment, curved-sides and speed-clamp tests) and `SourceStoreInstanceTests.cs` (D's minimal edit to `AssertDebitsTheGatesWork`'s allowance, `:37-51`).

**Never:**
- A skipped, excluded or `Explicit` test; a hash or byte-identity assertion; mutants; a bound widened to fit output.
- A fallback, alias, shim or second mechanism.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| Production formula in an expectation | `ContactKick`, `Shot`, `DriveTorque`, `ShaftBrake`/`JetWork`, `AtPowerCap` | relation on observed speeds, debits and balances, or a cited literal | defect value unknown: gameplay bound, said so |
| Production constant | `DriveResidual`, `ContactSlop`, `SpeedClamp`, `SubstepSeconds`, `LossBound`, `MinimumHalfExtent` | cited literal (ε_v 10⁻⁴ m/s, s_slop 0.2 mm, 64 m/s, h = 1/480 s, 1/512 m) | — |
| Duplicate test or row | same construction and assertions elsewhere | deleted, cover named | cover differs: kept |
| Built input a declaration reaches | target bytes written into the admitted world | declared through a scoped element declaration | — |
| Count | full round | `CuriousContraptions.tests` below 8,177 and all projects below 9,031, main `ff7ccb63`'s counts at the merge (the baseline `1571fbb9` read 8,158 / 9,012) | not below: not ready |

</intent-contract>

## Code Map

**Ownership.** Worktree `.claude/worktrees/lane-tqc-b`, branch `tqc-d`, baseline `1571fbb9` (origin/main). Implementation owner: the agent the coordinator dispatched on 19 December 2026, with three read-only audit agents and six implementer agents on disjoint test files (run log E2, E5). Review: the coordinator.

**Shape and tier.** One code slice, test-quality refactor plus policy text, with one dead production member deleted. Tier: **engine** (protocol Review tiers), for the `CuriousContraptions.Abstractions` deletion and the test-harness changes.

### Capability probe

1. **Capabilities.** All present: `LawScene` Runs with per-tick observation (exercised by `WorkshopPhysicsLawTests`), the integration harness's committed reads and accounting ledgers (`WorkshopIntegrationHarness.ObserveAccounting`, exercised by `WorkshopPhysicsEngineTests.HeavyPayloadTakesAPartialKickAndItsLaterContactsArePaidFromTheRemainder`), the prismatic motor read `PrismaticMotorRead.Impulse` (the drive row's committed last-substep impulse, exercised by `LinearPusherTests.ObstructionStopsTheHeadAndReportsBlockedWhileAnAdjacentWallDoesNot`), scoped element declarations (`DeclaredPhysics.Scoped`, exercised by `InteractionTargetTests`), `IslandEnergyEnvelope`. One helper added in a test file: `BumperObservations` (leave speed from a committed read; unsupplied conservation walk) in `ContactWorkInstanceTests.cs`, replacing the deleted `ContactKick`.
2. **Direct consumers.** `FiniteEnergyBalance.LossBound`: none in production; its two test callers rewritten. No test file added, deleted or renamed (registration check not needed).
3. **Open decisions.** None; decisions are in the Spec Change Log.
4. **Paths.** Under Files.

### Files

- Policy: `docs/testing-guidance.md`, `_bmad/custom/role-cards.md`, `_bmad/custom/bmad-build-auto.toml`, `bmad-build.toml`, `bmad-code-review.toml`, `bmad-review.toml`.
- Production (deletion): `CuriousContraptions.Abstractions/FiniteEnergyBalance.cs` (`LossBound`).
- Tests (38 files): the classes in run log E5's chunks 1a, 1b, 2, 3a and 3b, plus `InteractionTargetTests`.
- Docs and records: `_bmad-output/planning-artifacts/epics.md` (`:4614`, `:4617`, `:4644`, `:4652`, `:5130`), `docs/planning/elements/CAT-015-bumper.md`, `EL-195-pinball-bumper.md`, `deferred-work.md`, `sprint-status.yaml`, `TODO.md`.

## Tasks & Acceptance

**Execution:**
- T1. Delete the 24ag exemption clauses; `--bmad-check` on every route.
- T2. Re-derive the method inventory (run log E2) and audit it in three disjoint chunks (E4).
- T3. Fix each finding (E5), predictions written before the build.
- T4. The `:4617` Linear pusher case.
- T5. Planning-doc citations and records.

**Acceptance Criteria:**
- D1. Given the policy files, when searched, then no clause exempts ENGINE-ROW-KERNEL or limits the rules to slices started after a date; `--bmad-check` reports 0 structural findings on Auto, BuildReview, BuildOneshot, CodeReviewFull, CodeReviewNoSpec and ReviewEngineering.
- D2. Given each deleted test or row, when its cover is followed, then it exists and observes the same quantity. Check: run log E5.
- D3. Given each changed test, when read against the [reviewer checklist](../../docs/testing-guidance.md#reviewer-checklist), then its items hold. Check: review.
- D4. Given the Linear pusher on the default Battery held at a wall, then its push is 40 N at the defaults and 80 N and 30 N with `force` 100 N at 1.5 and 4 m/s, each within ±4 N. Check: `LinearPusherTests.ObstructionStopsTheHeadAndReportsBlockedWhileAnAdjacentWallDoesNot`.
- D5. Given the full local round, then 0 failed, `Skipped: 0`, both counts below main's at the merge, 8,177 and 9,031.
- D6. Given the maintainability gate, then PASS with 0 violations.

## Spec Change Log

- Decided 19 December 2026 by implementer under owner delegation — **`testing-guidance.md:178`** (the scope's `:177`): the ENGINE-ROW-KERNEL restatement carve-out is deleted with the others; sub-slice A did that restatement, so the sentence now says only that existing epics cases are brought to the convention by later planning.
- Decided 19 December 2026 by implementer under owner delegation — **`role-cards.md:85`** (the coordinator card, not on the scope's list): its "from the next slice" 24ag phrase is the same transitional exemption and is deleted with the listed ones. The 9A.46e maintainability and loop-economy "next slice that starts" clauses are not 24ag's and stay.
- Decided 19 December 2026 by implementer under owner delegation — **Linear pusher observable**: the held push at a wall (the committed drive impulse × 480), not a vertical lift, because a flat load is unstable on the spherical head; the case is three rows of the existing obstruction test (net +2 cases). The 4 m/s row declares the steepest admitted acceleration, 30 m/s², so the command reaches 4 m/s before the wall; its stalled work uses the guidance's max(1 %·F·v·t, F·b) form.
- Decided 19 December 2026 by implementer under owner delegation — **`FiniteEnergyBalance.LossBound` deleted**: with its two test tolerances rewritten (exact or 10⁻⁸·E bounds named from a one-ULP defect) it has no caller, and dead code stays out of the tree (Forward-Only).
- Decided 19 December 2026 by implementer under owner delegation — **`AtPowerCap` two-sided**: the drive at its power term is within ±1 % of λ_cap; one-sided, a drive bound by its effort instead (40 λ_cap) passed.
- Decided 19 December 2026 by implementer under owner delegation — **`DeclaredPrismaticDriveTests` without the shortfall term**: the per-tick bound is the literal grant plus 0.005 J; the diagnostics read through a production row-source key goes; by design the shortfall is 0 (under the Multi-Domain §1 drive ledger a shortfall is only the part of a stopped solve's excess the payer's unreserved amount cannot cover, and the request lane's unreserved balance covers the excess up to the grant), and `epics.md:4644` states that reason (corrected on review I-L2, which rejected the earlier reason, observed output).
- Decided 19 December 2026 by implementer under owner delegation — **named targets declared**: `InteractionTargetTests`' two non-selected-body controls declare `TargetSelector.Named` on a scoped Bumper or Switch declaration instead of writing target bytes into the admitted world (a declaration produces the condition, so the test-only interface is not justified).
- Decided 19 December 2026 by implementer under owner delegation, superseded on review B-F8 — **reverse rows**: every mirror or reverse row the candidate deleted is restored (the slop-band (false, −0.04, 0) row, `WorkshopPhysicsLawPrismaticTests.ASprungBodyHeldByItsLockRowsDecaysAtItsDeclaredRate(reverse)` and Fan's (SelfContained, false, true) row): they are cheap and guard order and sign defects.
- Decided 19 December 2026 by implementer under owner delegation, amended on review B-F2 and B-F9 — **transaction and layout counts**: AirflowSupply's 136 and RevoluteDrive's `DriveSlots` stay replaced by the routed outcome; StateLatch's contact-node count stays deleted. Restored: Fan's ledger restoration after Reset → Run → Advance(1), as all 1000 store charges (each store 0.01 J ± 0.001 J, the battery 10 J ± 0.01 J), and StateLatch's prismatic index 0 as a labelled precondition.
- Decided 20 December 2026 by implementer under owner delegation (review B-F9) — **`DeclaredPrismaticDriveTests` peak power ≥ 85 W, not 60 W**: the declared load gives a peak of about 109 W; the defect, a kernel reading the effort lane (60) as its power cap, predicts ≤ 60 W, so a 60 W bound sits on the defect's own value; 85 W is inside half the 49 W gap.
- Decided 20 December 2026 by implementer under owner delegation (review I-L3) — **q/−q shortest arc**: the end-angle and peak-spin comparison between the two sign Runs is replaced by a per-tick bound on the short-way frame angle in both Runs (start + 0.0044 rad, half the long arc's 0.0087 rad rise): a long-arc Run also ends restored with no committed spin, so no gameplay tolerance on the old quantities separates it.
- Decided 20 December 2026 by implementer under owner delegation (review I-L1) — **`WeightTests` `unrolled == 0` not restored**: it reads row families through the `RowAssembled` hook, which testing guidance checklist item 11 forbids as an outcome; at rest rolling resistance does no work, and the observable failure (a near-flat ring's wobble that keeps spinning) is caught by the tilted rows' at-rest, sleep-threshold and 2 mm creep checks and by the resisted rows of `AFullTorusRollOnAPlaneIsInvariantToItsInitialAxialPhase`; the cover is recorded in the test.
- Decided 20 December 2026 by implementer under owner delegation (review B-F4) — **`WorkshopPhysicsLawPrismaticTests.AMovingTiltedPairPreservesReactionMomentumAndBoundedTotalEnergy`**: angular momentum is now taken about the pair's centre of mass, not the world origin (about the origin r × p adds about 4.4 kg·m²/s of lever arm a relative bound must not count), and the per-component 0.01 kg·m²/s bound becomes a norm bound of 2 % of |L₀| = 0.017 kg·m²/s, the Physics Core §5.4 by-eye bound. For a drift along one axis this is up to about 1.7× looser than the old bound; it is derived from §5.4, not fitted to output. The defect (a reaction through a stale frame or isotropic inertia) has no closed-form predicted drift, so the bound comes from the named gameplay tolerance.
- Review B-F10, no change: ENGINE-ROW-KERNEL's structural checks are restated as architecture guards G1–G6 in its epics acceptance (`epics.md#row-kernel-architecture-guards`, by sub-slice A, `a9a48b09`), as the deleted `testing-guidance.md:178` text required.
- STOP resolved 20 December 2026 by coordinator ruling I-M2: the unpaid rows read §7 Island Energy past the event window (`AReorientingAnisotropicBoxGainsNoUnpaidEnergyFromItsContact`, the ruling's fallback, after its free-tumbling control could not isolate the contact, run log E8), and the paid rows assert §7 Store & Drive Ledgers with no rounding term (`AReorientingAnisotropicBoxGainsNoMoreKineticEnergyThanItsStorePaysInOneTick`); the original entry follows.
- STOP to the coordinator (an allowance no design row gives) — **`WorkshopPhysicsLawTests.AReorientingAnisotropicBoxReceivesNoMoreKineticEnergyThanItsContactWorkDebit`**: its allowance carries 9.81 × 2e-4 J on a body declared with zero gravity, which no §7 row gives. Contact Event Energy bounds the event's kinetic energy by its start plus Relax work plus the budgeted rows' pass work, with no rounding term; the ledger term Σ|λ|·ε_v applies only to the paid rows (none in the 0-preload rows), and the free gyroscopic integration's energy change over a tick, which this anisotropic tumbling body shows, is stated by no design row. No defect-predicted or cited bound can be written without a design reading of that integration error, so the test is unchanged and the case is the coordinator's to rule on (keep as is with a label, or a design row for it).
- Decided 19 December 2026 by implementer under owner delegation — **`SourceStoreInstanceTests.cs:37-51`, a parallel-lane file**: the brief allows a minimal edit where D's list requires it. The helper's `work / (1 << 20)` "for its f32 sums" terms are deleted; the one ledger allowance, 4·F_max·h·ε_v = 5 × 10⁻⁵ J a tick, bounds both sides (failures: the on-or-off drive short by the whole tick work, up to 1 J; a source drained by work its row did not do). The merge with `engine-drive-source-settlement` resolves this hunk.
- Decided 19 December 2026 by implementer under owner delegation — **`ANonPositiveOrNonFiniteRadiusWidthOrMassIsRejectedAtomically` renamed `…IsRejectedAtAdmission`**: its reference-world lines (the only atomicity check) were deleted as unable to observe a refused admission, so the name overclaimed; only historical logs cite the old name.

## Review Triage Log

Independent review of `9ea6484d` (B = blind, I = informed), both Fail; the production change and the exemption deletion pass. Every confirmed finding is fixed in the review-fix batch (run log E8) and returned for independent re-review.

| ID | Finding | Disposition |
| --- | --- | --- |
| I-M2 | The STOP: an allowance no §7 row gives (`AReorienting…`) | Fixed by coordinator ruling I-M2 (20 Dec): the free-tumbling control, the primary reading, could not isolate the contact (the contact Run read +1.2e-6, +1.3e-5 and +2.4e-6 J above it, positive at each yaw, about three decades below the named +11.25 mJ defect); the fallback, §7 Island Energy past the window over 30 ticks, holds at all three yaws (`AReorientingAnisotropicBoxGainsNoUnpaidEnergyFromItsContact`). The paid rows assert §7 Store & Drive Ledgers, debit + Σ\|λ\|ε_v + W_shortfall, no rounding term (`…GainsNoMoreKineticEnergyThanItsStorePaysInOneTick`). No exception needed. |
| B-F1, I-L1 | Per-occurrence invariants lost in the Bumper walk and HeavyPayload | Fixed: `BumperObservations.AssertUnsuppliedLedger` checks every occurrence (Paid ⇔ debit > 0; Passive only when unpayable or no kick needed; each paid kick against its own leave speed and balance) |
| B-F2 | Ledger restoration after Reset not re-asserted | Fixed: all 1000 store charges and the 10 J battery draw after Reset → Run → Advance(1) |
| B-F3 | Fan and Windmill bands admit the ¾-grant defect | Fixed: Fan [0.03, 0.04] m/s and [360, 401] J; Windmill [9, 12] rad/s, each inside half the gap to the ¾ grant |
| B-F4 | Failure notes without the defect's predicted value | Fixed: Weight creep, ContactBlock drift/turn/transient, Restitution flat spin and slop, Prismatic anisotropic L (2 % §5.4 by-eye bound about the centre of mass), Cylinder SlopEnergy, Trampoline lateral |
| B-F5 | Shaft-paid upper bounds admit the stopping-substep defect | Fixed: 0.139 J (shared rotor, defect 0.1429) and 0.2982 J (coupled, defect 0.2994) |
| B-F6 | RotaryAirflow passes with the §4 reaction-pair debit dropped | Fixed: separate pair-debit assertion, [0.02, 0.065] J around ≈ 0.0435 J |
| B-F7 | Cap-on-plane contact count weakened to non-empty | Fixed: exactly 4 cap points per pose (the §5.2 manifold contract) |
| B-F8 | Mirror/reverse rows deleted | Fixed: the three rows restored (Spec Change Log) |
| B-F9 | LinearPusher stall window, Trampoline crossing x, StateLatch index 0, DeclaredPrismatic peak power | Fixed: stall detected inside a 120-tick guard, bounds 0.6/1.2/1.2 J from max(1 % F·v·t, F·b); crossing x within ±0.43 m; index-0 precondition; peak power ≥ 85 W (deviation from 60 W, Spec Change Log) |
| B-F10 | ROW-KERNEL structural checks as architecture guards? | Verified, no change: G1–G6 in `epics.md#row-kernel-architecture-guards` (sub-slice A) |
| I-L1 | Lost covers: Weight `unrolled == 0`, RotaryAirflow `mechanical ≤ Work + allowance`, Fan `Debit > 10` | Fixed: the RotaryAirflow bound and the Fan precondition restored; `unrolled == 0` recorded as covered (Spec Change Log) |
| I-M1 | Production constants as bounds in PrismaticRetention and LatchSupplyFixture | Fixed: nine instances to cited literals (0.5 mm §7 Joint Rest Error, 0.01 m/s §5.3); the LinearPusher and DeclaredPrismaticDrive instances added to sub-slice E's list (`deferred-work.md:611`) |
| I-L2 | `deferred-work.md:611` `MinimumHalfExtent` claim; Spec Change Log Fan line; `epics.md:4644` reason | Fixed: the scene-input reads named; the reverse-row line superseded; the design reason stated |
| I-L3 | Prismatic q/−q tolerance without a gameplay derivation | Fixed: replaced by the per-tick short-arc bound (Spec Change Log) |
| Evidence | Text warning counts for all five builds | Fixed in the full round's log (run log E9) |

## Design Notes

**Element-free design answers.** Behaviour: none changes; tests only, plus one dead production member removed. Reusable: no primitive added. Declared: nothing. Execution: unchanged. Ownership: unchanged. Data: no wire, schema or save change. Lifecycle: unchanged.

**Engineering rules.** E5 (forward-only): `LossBound` deleted with no shim; E7 (testing guidance) and E8 (scope) apply; E9 runs. E1–E4 and E6 not applicable.

## Verification

Executor: the implementation owner. Evidence under `.tools/tqc-d-evidence/`.
- `--bmad-check`: `bmad-check-start.log`, `bmad-check-after.log`, `bmad-check-after-2.log` (all exit 0, structural findings 0).
- Build: `own-build-2.log` (0 warnings, 0 errors).
- Affected classes: `own-test-2.log` (1,868 passed, 0 failed).
- Maintainability gate: `maintainability.log` (PASS, 0 violations).
- `git add -N`; `git diff --check 1571fbb9`: clean.
- Full local round per the [local test authority](../../docs/delivery-workflow.md#local-test-authority) under `caffeinate -i`: run log E6.
- Review-fix batch: affected classes run log E8; merged with main `ff7ccb63` (`9d2fd5ad`), fix `b2348533`; full round 2 on `b2348533`: 17 / 131 / 332 / 374 / 8,160 passed, 0 failed, `Skipped: 0`, five compiler-log builds 0 warnings; maintainability PASS; `git diff --check origin/main` clean (run log E9, evidence `merged-2/`).

### Acceptance-to-test table

| Row | Test or check | Run |
|---|---|---|
| D1 | policy search; `--bmad-check` six routes | E1, `bmad-check-after*.log` |
| D2 | run log E5 | review |
| D3 | reviewer checklist | review |
| D4 | `LinearPusherTests.ObstructionStopsTheHeadAndReportsBlockedWhileAnAdjacentWallDoesNot` (3 rows) | `own-test-1.log`; full round |
| D5 | full local round | 0 failed, `Skipped: 0`; 8,160 / 9,014 on the merge against main `ff7ccb63`'s 8,177 / 9,031 (−17 / −17; run log E9 and E10); at `9ea6484d` over `1571fbb9`, 8,139 / 8,993 (−19 / −19; run log E6, round 3) |
| D6 | maintainability gate | `maintainability.log` |

## Publication receipt — 20 December 2026

- SnapshotApproval Pass on `5d8871c65a9953603f5fc14be4cc93775cb06ac4` (coordinator, 20 December 2026; both independent rechecks passed, no blockers).
- `git ls-remote origin refs/heads/main` before the push: `ff7ccb63610019d7920d008f346b00ef2566c5c6`; `git merge-base --is-ancestor ff7ccb63 5d8871c6`: true. `git push origin 5d8871c65a9953603f5fc14be4cc93775cb06ac4:refs/heads/main`: `ff7ccb63..5d8871c6`. `git ls-remote` after: `5d8871c65a9953603f5fc14be4cc93775cb06ac4`.
- Full local round 3 on `5d8871c6` (evidence `.tools/tqc-d-evidence/merged-3/`, `env.log` HEAD `5d8871c6` before and after, `git status --short: []`): WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, `CuriousContraptions.tests` 8,160 = 9,014; 0 failed, `Skipped: 0` in every project. The five compiler-log builds (playtest, solution, web, CheckStagedTests, VerifyPolicy) 0 warnings, 0 errors; maintainability gate PASS (0 violations); `git diff --check origin/main` clean.
- Remote build, Pages artifact and deployment are unverified (owner instruction, 29 October 2026: no CI wait). Browser qualification is pending until the post-catalogue E2E phase.

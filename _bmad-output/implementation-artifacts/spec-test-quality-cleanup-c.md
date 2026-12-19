---
title: 'test-quality-cleanup C: the other 23 ENGINE-ROW-KERNEL test classes to the test-quality rules; engine Reset, store Clear and G_rem deleted'
type: 'refactor'
created: '2026-12-19'
status: 'done'
baseline_revision: '7fe5f8b4'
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

# test-quality-cleanup, sub-slice C

Sprint key `test-quality-cleanup` ([scope](deferred-work.md#test-quality-cleanup), the **C** bullet; owner decision 24ag; the owner's instruction of 16 December 2026). Run log: `run-logs/spec-test-quality-cleanup-c.md`. One candidate with one approval, on a parallel lane (branch `tqc-c` from `7fe5f8b4`), under the owner's direction of 19 December 2026 (plan, implement, test and commit in one pass; decide spec questions as recommended for the game; stop only for an unstageable case, a cut of acceptance, or an unsure production deletion).

<intent-contract>

## Intent

**Problem.** The 23 test classes ENGINE-ROW-KERNEL added that sub-slices A and B do not own assert on built tables that Runs could stage, copy production constants and formulas into expectations, duplicate one rule in several places and repeat one-body scenes in reverse declaration order. Three engine items routed to C stay open: the stores' `Clear()` called only by the engine's Reset on a fresh engine (`#carried-state-reachability`), the store-paid drive branch of `BudgetResolver.Resolve` (`#store-paid-drive-branch`) and the G_rem clause of `LedgerPayers.SubstepGrant` (`#substep-grant-remainder`).

**Approach.** Bring the 23 classes to the [test-quality rules](../../docs/testing-guidance.md#test-quality-rules): rewrite built cases to Runs where a Run stages them; delete covered tests under the T0 stop rule; replace production constants and formulas with cited literals or observed relations; keep a reverse-order row only where declaration order can reach the outcome. Add the four Runs `#row-kernel-uncovered-cases` assigns to C. Decide the three engine items forward-only: delete the engine's `Reset()` with the four `Clear()`s and the BVH `Reset()` (a second mechanism beside re-admission), keep the store-paid branch (a planned story needs it), delete G_rem (one rule, G_sub = grant/N).

## Boundaries & Constraints

**Always:**
- Every deleted test passes T0: its covering assertion's `file:line`, the defect it caught, and why the cover observes the same quantity; otherwise it is kept. Run log E3 holds the tables.
- A kept built case states in the test which condition no Run produces. Read hooks appear only as labelled setup preconditions.
- Every changed tolerance names its defect, its predicted value and the correct value, inside half the gap. Expected values are cited literals or relations between observed quantities, never production constants or formulas.
- Production changes are deletions only, each checked against docs/design and the element-free design guide (Design Notes).
- Restated ENGINE-ROW-KERNEL cases in `epics.md` that name a deleted or renamed test are updated in this candidate; an assertion recorded as covering a deleted test that C changes keeps that coverage (citations moved in `deferred-work.md`).
- Do not touch sub-slice B's ten classes; keep `LawWorld.Inputs` and `Closing` calls as on main.

**Never:**
- A skipped, excluded or `Explicit` test; a hash or byte-identity assertion; mutants; widening a bound to fit output; tuning a rig past its one predicted attempt.
- A fallback, alias, shim or second mechanism left behind a deletion.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| Covered test | built or Run case another assertion observes | deleted; cover in run log E3 | T0 fails: kept |
| Stageable built case | a Run can produce the condition | rewritten to a Run, one predicted attempt | prediction fails: kept built, recorded |
| Unstageable case | no Run produces it | kept built with its reason in the test; listed as a STOP | — |
| Reverse-order row | one dynamic body, or uncoupled bodies | deleted (epics `:4651` restated) | coupled bodies or a shared store/region/group/payer: kept |
| Reset of carried state | a Run then Reset | re-admission into a fresh engine forgets it | — |
| Count | full round | `CuriousContraptions.tests` below 8,288 and all projects below 9,142 | not below: not ready |

</intent-contract>

## Code Map

**Ownership.** Worktree `.claude/worktrees/lane-tqc-c`, branch `tqc-c`, baseline `7fe5f8b4` (origin/main). Implementation owner: the agent the coordinator dispatched on 19 December 2026, with three chunk agents that edited disjoint test files (run log E2). Review: the coordinator.

**Shape and tier.** One code slice, test-quality refactor with production deletions. Tier: **engine** (protocol Review tiers): production deletions in `CuriousContraptions.Simulation` (the engine's carried-state lifecycle and the drive ledger's substep share).

### Capability probe

1. **Capabilities.** All present: `LawScene` Runs with per-tick observation (`WorkshopPhysicsLawTests.cs`), `LawScene.InOrder` for reversal theories, the integration harness's Reset and replay (`DeviceDiscardRetryTests.cs:462-467`), transport admission of `LawScene` bytes (`CarriedStateRollbackTests.Admitted`), `IslandEnergyEnvelope.Run`, the solver diagnostics read, chamber regions and finite-work requests on a Run. One helper added: `LawScene.SharingRegion`, a partial class at the end of `FiniteWorkActuatorRowTests.cs` (two actuators on one region).
2. **Direct consumers.** `WorkshopPhysicsEngine.Reset()` callers: `BrowserGpuTransport.Initialize`, `LawWorld.Step`, and test call sites (all removed). `RowWarmStore/CaptureReactions/ChamberDepartures/ShaftAllowances.Clear()` and `WorkshopDynamicBvh.Reset()`: only the engine's `Reset()` and tests. `LedgerProvision.Settle`/`Debited` and the three-argument `SubstepGrant`: only the row ledger's tick end and tests. Deleted test file: `AirflowStepLoopTests.cs` (registration check, Verification).
3. **Open decisions.** None; the three engine items are decided (Spec Change Log), and the STOPs are reported, not open.
4. **Paths.** Under Files; none on the data-only allow-list except the records.

### Files

- Production (deletions): `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs` (`Reset()`), `BrowserGpuTransport.cs` (its call in `Initialize`), `WorkshopDynamicBvh.cs` (`Reset()`), `Rows/RowWarmStore.cs`, `Rows/CaptureReactions.cs`, `Rows/AirflowStep.cs` (`ShaftAllowances.Clear`), `Rows/FiniteWorkAdmission.cs` (`ChamberDepartures.Clear`), `Rows/LedgerPayers.cs` (G_rem), `Rows/LedgerProvision.cs` (`Settle`, `Debited`, the per-lane debit), `WorkshopPhysicsEngine.RowCapture.cs` (the `Settle` call).
- C's classes: `AirflowShaftRatingTests`, `AirflowStepTests`, `AirflowStepLoopTests` (deleted), `ColliderAdmissionMinimaTests`, `ContactWorkKickTests`, `ContactWorkReleaseHookTests`, `ContactWorkReleaseReaderTests`, `DriveInRestitutionGroupTests`, `FiniteWorkActuatorRowTests`, `FrictionBoundTests`, `PushCapTests`, `ReleaseAdmissionTests`, `RestitutionPassTests`, `RestitutionRunTests`, `RevoluteComplianceAdmissionTests`, `RevoluteDriveAdmissionTests`, `RollingResistanceTests`, `RotaryCaptureRowTests`, `RowKernelLoadRatioTests`, `RowKernelRestRunTests`, `RowLawTests`, `ShaftPaidJetAllowanceTests`, `TransmissionRowTests`.
- Dependents of the deletions: `CarriedStateRollbackTests`, `LedgerProvisionTests`, `AirflowGeneralityTests`, `DeclaredPrismaticDriveTests`, `WorkshopPhysicsLawCylinderTests`, `RevoluteDriveTests`, `WorkshopPhysicsEngineTests`, `WorkshopPhysicsLawTests` (`LawWorld.Step`'s reset only), `DeviceDiscardRetryTests` (a summary naming a deleted test).
- Docs and records: `docs/design/multi-domain-simulation.md` (drive ledger: G_sub = grant/N; the unreserved amount of a grant lane), `docs/design/architecture-and-isolation.md` (Reset's one mechanism), `_bmad-output/planning-artifacts/epics.md` (ENGINE-ROW-KERNEL cases `:4610`, `:4623`, `:4627`-`:4630`, `:4638`, `:4643`, `:4646`, `:4649`-`:4652`), `deferred-work.md`, `sprint-status.yaml`, `TODO.md`.

## Tasks & Acceptance

**Execution:**
- T0. Stop rule for every deletion (run log E3).
- T1. The 23 classes per run log E3, one chunk agent per disjoint set (E2), each with the `#row-kernel-uncovered-cases` Runs it owns: `:4610` (R = 2047 knob rows), `:4628` (second window, 45° turn, refused-request lifetime), `:4629` (the delayed release), `:4652` (the shared bounce). One predicted attempt each.
- T2. `TransmissionRowTests`' raw ABI impulse read rewritten to an observable of the box-row bound (A's committed work).
- T3. The three engine decisions (Spec Change Log), with their dependents and the docs.
- T4. `epics.md` restated cases and `deferred-work.md` citations; records.

**Acceptance Criteria:**
- C1. Given each deleted test, when its run-log row is followed, then the cover exists at that line, observes the same quantity and fails on the named defect. Check: run log E3.
- C2. Given each changed or added test, when read against the [reviewer checklist](../../docs/testing-guidance.md#reviewer-checklist), then its items hold. Check: Verification Gap layer.
- C3. Given the deleted engine `Reset()` and `Clear()`s, when the tree is searched, then no caller remains, and a Run, Reset and replay matches a fresh Run on every carrier rig. Check: search (run log E5); `DeviceDiscardRetryTests.ADiscardedTickLeavesNoCarriedStateInItsRetry` (8 cases).
- C4. Given G_sub = grant/N, when drives share a battery over a Run, then the existing ledger Runs hold. Check: `DriveRequestSplitTests`, `DriveLedgerGrantTests` in the full round.
- C5. Given the four new Runs, then each passes inside its predicted bound on its first attempt. Check: the tests named in the acceptance-to-test table.
- C6. Given the full local round, then 0 failed, `Skipped: 0`, and both counts below 8,288 and 9,142.
- C7. Given the maintainability gate, then PASS with 0 violations and both canaries.

## Spec Change Log

- Decided 19 December 2026 by implementer under owner delegation — **carried-state reachability: delete the engine's `Reset()`**, with its call in `BrowserGpuTransport.Initialize`, `WorkshopDynamicBvh.Reset()`, the four stores' `Clear()` and `LawWorld.Step`'s reset of a reused engine. Rationale: its only production caller ran it on a fresh engine, and a real Reset re-admits a fresh engine, so it was a second mechanism (Forward-Only). The kept-half Clear tests and the reused-engine Runs go with the mechanism; their outcome, Reset forgetting each carried state, is observed through the remaining mechanism by `DeviceDiscardRetryTests.cs:462-467`. The owner's "Keep until C" exception ends.
- Decided 19 December 2026 by implementer under owner delegation — **store-paid drive branch: keep.** Rationale: Multi-Domain §1 specifies the store's L4 rows split by demand, drives included, and the planned ENGINE-SUPPLY-DEMAND acceptance (`epics.md:4721-4735`: the drive and kick on one store, the 1 J holding drive) needs it; deleting it would cut a planned story's acceptance. Its eleven built cases stay; ENGINE-SUPPLY-DEMAND owns proving it.
- Decided 19 December 2026 by implementer under owner delegation — **G_rem: delete**, so G_sub = grant/N, with `LedgerProvision.Settle`, its per-lane debit and `LedgerProvisionTests.TheNextSubstepsShareIsTheGrantLeftWhenItIsBelowGrantOverN`; Multi-Domain §1 updated. Rationale: L8 debits a lane at most its substep amount (`DriveLedger.Charge`, `Pay`; airflow receivers only reserved energy), so the clause bound only by f32 rounding.
- Decided 19 December 2026 by implementer under owner delegation — **declaration-order rows on their merits** (the scope's C bullet): a reverse row is kept where order can reach the outcome (two or more dynamic bodies coupled in one island, or releases, drives, sources or captures sharing a store, region, group or payer) and deleted for one dynamic body against static geometry. `epics.md:4651` restated to this rule. Rationale: a reversed one-body scene renumbers only static handles, whose row order the canonical pair order fixes (guard G6), and at the baseline every such reverse row passed its forward assertions.
- Decided 19 December 2026 by implementer under owner delegation — **`:4629` scene**: the delayed release drops the 1 kg sphere 0.5037 m at the same moment as the 2 kg sphere, not 0.5 m one substep later; rationale: the written scene leaves an 11.4 mm gap in the closing substep, outside the 10.5 mm speculative margin, so it cannot show the case; the restated case says so.
- Decided 19 December 2026 by implementer under owner delegation — **`RestitutionRunTests` edge-landing bound** replaced: from `IslandEnergyEnvelope.RoundingPerKilogram` × m (10⁻⁵ J, a test-project rounding constant) to m·g·2.5 mm (24.5 mJ), half the 49 mJ of a bounce 5 mm higher than its drop, the art-to-collider offset §7 treats as invisible. Justified by that defect, not by output.
- Decided 19 December 2026 by the coordinator under owner delegation — **static named chamber target: fix in C.** Physics Core §5.5 is the authority: a static `NamedBody` target is admitted and reads `Empty`. Forward-only: the refusal is deleted at both layers (`ChamberSceneValidation`'s motion test, now "Chamber names no admitted target."; `PhysicsGpuAbi.ChamberTarget`'s dynamic check, the payload, candidate and departing slots keeping theirs), and the shared runtime matcher `PhysicsGpuAbi.MatchesTarget` becomes a pure membership test (kind, slot shape and body range checked; membership dynamic bodies only, as before), so a policy naming a static body matches nothing. No mode or flag; the other families' declaration decoders (sensors, guides, triggers, contact work) keep their own dynamic-target admission. Covered by the `Extra.StaticNamed` row of `FiniteWorkActuatorRowTests.ARequestReadsTheFirstResultThatApplies` and the raw-decode row in `IndependentResidenceGuideTests`.
- Decided 19 December 2026 by the coordinator under owner delegation — **`DriveInRestitutionGroupTests` drive-and-kick: accepted as built.** Reason: a release's owner must be static, so no release rides a driven head and no Run stages the case.
- Decided 19 December 2026 by the coordinator under owner delegation — **G_rem consequence for `#law-harness-supply-per-tick`**: the coordinator reconciles that entry at merge; C does not edit it.
- Decided 19 December 2026 by the coordinator under owner delegation (review round 1) — **no engine-reuse path**: `LawWorld.Step` always constructs its engine; a caller that needs it does not pass one in. Implemented by the implementer as `Step(ticks, observe, supplied, prepare)`: Step constructs `new WorkshopPhysicsEngine(scene.DrivenSurfaces)` (the scene's driven surfaces, as the device admits them, `WorkshopGpuDevice.cs:122`, `BrowserGpuTransport.cs:51`) and hands it to `prepare` before tick 1. Decided 19 December 2026 by implementer under owner delegation, rationale: diagnostic hooks (`RowAssembled`) must be installed before the first tick, which a return value or an `out` parameter cannot do; `prepare` receives the engine and cannot supply one, so no engine outlives its Run.
- Decided 19 December 2026 by the coordinator under owner delegation (review round 1) — **IslandEnergyEnvelope ruling**: the shared envelope is the one test reading of §7 Island Energy, and its `RoundingPerKilogram` is part of that reading; no test adds its own island-energy rounding constant or tolerance. The `RestitutionRunTests` edge-landing bound of m·g·2.5 mm (the entry above) is withdrawn in favour of the envelope.
- Decided 19 December 2026 by the coordinator under owner delegation (review round 1) — **EF-Incomplete, the spent-lane drive**: the "off drive" clause of Multi-Domain §1 and `RowDebitTests`' spent-lane row are deleted with their unreachable case (with G_sub = grant/N a drive lane cannot be spent within a tick, and a source with no balance closes no route). The coordinator's instruction also named `BudgetResolver.Delivers`' zero-lane case; it stays under the instruction's own STOP condition (reported): the case is one test, `if (!Delivers(table, payers, r)) Unpaid` (`BudgetResolver.cs:62`, `:196-202`), with no drive-only part to remove, and other payers reach its false branch — the kept store-paid branch (decision above) when the store's balance fails the payable test, and rotary capture rows, whose payers are their sources' payers (a shaft-paid source's grant holds 0 in a Run's first substep, `WorkshopPhysicsEngine.RowAirflow.cs:207-208`; a capture above cut-in may get no consumer, `AirflowStep.cs:94`). Deleting it would let such a row reserve from a payer with nothing left.
- Decided 19 December 2026 by the coordinator under owner delegation (review round 1) — **carried-state removal folded into C**: the owner's line "Any production removal… needs its own engine-tier slice" is met by C itself, authorised by the coordinator under the owner's 19 December "swing big" direction as an engine-tier candidate proved by the full round.
- Decided 19 December 2026 by implementer under owner delegation (review round 1 repair) — **committed chamber read model**: the restored Run `FiniteWorkActuatorRowTests.ADepartingRegionReadsBusyBeforeItsUnresolvedSeat` found that `ChamberRegionRead.Validate` refused the state the engine commits for a departing region whose sample is unresolved (Departing, occupancy 0, the departing payload), so the device's candidate validation would fault such a tick. Physics Core §5.5 is the authority (`Departing` overrides the sampled phase until the departure ends), so the read model follows the engine: `Departing` may carry occupancy 0, and a departing payload appears only with phase `Departing` (the former allowance for `GeometryUnresolved` with a departing payload, a state the engine never commits, goes). Rationale: one rule for the committed observation, the design's.
- Decided 19 December 2026 by implementer under owner delegation (review round 1 repair) — **the bouncing-bodies Run keeps one Run, not two compared**: the coordinator's item asked to keep two fresh runs compared with each other, but the test has no cross-run comparison (commit 7e12c945 deleted it under the no-identity rule); with every Step on a fresh engine a second identical Run adds nothing, so `WorkshopPhysicsLawRestitutionTests.BouncingTumblingAndFallingBodiesKeepTheirMotionAndSupport` is one Run with all its behavioural assertions. The same holds for `WorkshopPhysicsLawCylinderTests.AMixedSceneDescendsRotatesAndStaysSupported`.
- Decided 19 December 2026 by implementer under owner delegation (review round 1 repair) — **built cases that keep the kernel's substep interface**: `DriveInRestitutionGroupTests`' drive-and-kick case (accepted as built) keeps Resolve → Push → Finish → Charge because each stage produces one acceptance reading of `epics.md:4629` (the drive cap and the launch from Push/Finish, the store's fall from Charge); `FrictionBoundTests` keeps `SubstepPasses.Push`/`Finish` with the friction pass mask withheld because the step-1 normal it bounds exists only inside the solve. Both call production stages, not copies of their formulas, and state their no-Run condition.
- Decided 19 December 2026 by the coordinator under owner delegation (rulings on the round-1 hand-back, ruling 1) — **`BudgetResolver.Delivers` stays**: the implementer's STOP is accepted. Store-paid and rotary-capture payers reach its false branch, so it is the one payable check, not a drive-only case; only the drive-lane spent clause (Multi-Domain §1) and its `RowDebitTests` row are removed. No contract or deferred-work line says the zero-lane case is deleted (checked: this contract, the run log, `deferred-work.md`, `TODO.md`, `sprint-status.yaml`, `epics.md`, `docs/design`, the commit message).
- Decided 19 December 2026 by the coordinator under owner delegation (ruling 2) — **mirroring exceptions**: `DriveInRestitutionGroupTests` and `FrictionBoundTests` stay built, each labelled in its test "Coordinator exception (coordinator ruling under owner delegation, 19 December 2026): kept … because no Run reaches …" with its no-Run reason, cited to `deferred-work.md#kernel-branch-reachability`. That entry is lane B's (`5f51697e`, not on C's base), so C did not create it; on the coordinator's later ruling C appended its items to it in its merge with main (below). RotaryCapture's `Solve` path is reached by a Run, so by the ruling's own condition its test is converted, not labelled (next entry).
  - Appended to `deferred-work.md#kernel-branch-reachability` in C's merge with main (with the target-flip test, below): `DriveInRestitutionGroupTests` (2 cases; no Run reaches a release on a driven body: a release's owner must be static, "Contact work requires a static owner, exact reservoir and a dynamic target.", `PhysicsDeclarations.cs:442`, `PhysicsGpuAbi.ContactWork.cs:68`; becomes a Run if a release may ride a dynamic owner); `FrictionBoundTests.AFrictionPatchExceedsMuTimesItsCommittedNormalOnlyOnItsFirstLoadedSubstepAndNeverItsStepOneNormal` (4 cases, on a Run's captured views; no Run reaches the step-1 normal, an impulse inside the substep's solve replaced by step 3's re-solve before anything is committed, nor a per-patch committed impulse on the two-rail seat; becomes a Run if the solver commits per-patch impulses as an observable).
- Decided 19 December 2026 by implementer under owner delegation (ruling 2's condition) — **RotaryCapture's `Solve` test converted to a Run**: a Run reaches its path; the cart rig held at 0 rad/s is that path in production (a capture row against a held rotor, L8's blade record, the pair on the nozzle in the next substep). `TheDrivingPartReactsOnTheNozzleInTheNextSubstep` and the `Solve` helper are deleted, and the `Nozzle`, `Source` and `Relative` constants and `Record`'s base-entry parameter with them. Its clauses: the one-substep lag, which the 1 s cart Run cannot resolve (4.2 mN·s inside its 0.04 N·s), becomes the Run `ACartMountedSourcesRecoilStartsOneSubstepAfterItsJet` (one tick, both declaration orders, 12.5 mN·s ± 2 mN·s, half the gap to a first-substep reaction at 16.7 mN·s or a two-substep lag at 8.3 mN·s); the nozzle pushed back by the jet's 2 N is `ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart`'s held-at-0 rows; the pair's balance (no net momentum or moment, no moment about the hinge on the rotor, none on the base for an aligned branch) is the aligned row of `AnObliqueBranchsMomentAboutTheHingeReactsIntoTheBase`; a rotor turned only by its row is `AnObliqueSourceTurnsTheRotorOnlyThroughTheRow`. Its last clause, a substep whose capture emits no row recording no blade impulse, is the Run `AResumedJetsRecoilStartsOneSubstepAfterIt` (corrected after the merge, triage R4: a jet paused by its source and resumed reacts one substep late, as a fresh jet does, so no record is kept across the substeps that emitted no row). `ACaptureWhoseTargetFlipsSignAtItsCapIsSolvedOnItsNewSide` also runs Resolve → Push → Finish inline; the ruling did not name it, so it was reported to the coordinator and labelled at the merge (below).
- Decided 19 December 2026 by implementer under owner delegation (review round 2, new defect 1) — **launch bounds for the two mixed scenes**: the clamp checks `Speed <= 64`, `Spin <= 128` in `WorkshopPhysicsLawRestitutionTests.BouncingTumblingAndFallingBodiesKeepTheirMotionAndSupport` and `WorkshopPhysicsLawCylinderTests.AMixedSceneDescendsRotatesAndStaysSupported` could not fail. Each scene now has a speed and a spin bound halfway from its own maximum to the clamp, derived from the energy it holds above rest (contacts only take energy out): the bouncing scene's 22.7 J on 1 kg bodies, 6.7 m/s and 65 rad/s on the box's 0.0108 kg·m², bounds 35.4 m/s and 96.4 rad/s; the mixed cylinder scene's 17.6 J, 8.4 m/s on its 0.5 kg box and 81 rad/s on that box's 0.0054 kg·m², bounds 36.2 m/s and 104.3 rad/s. The defect named is a launch.
- Decided 19 December 2026 by the coordinator under owner delegation (rulings after `e3509aaf`) — **the target-flip test is labelled, reached but not observable**: convert it only if the engine reports an island discard a Run can read. It does not: each solve record counts work-cap stops, stalls and certificate stops (`SolverDiagnostics.cs:5-6`), and a discard (`IslandKernel.cs:372-378`) only marks rows Discarded in the passes' status column and restores the island's velocities (`SubstepPasses.cs:112-119`), which no Run read carries. So `ACaptureWhoseTargetFlipsSignAtItsCapIsSolvedOnItsNewSide` carries ruling 2's label, naming the Run that reaches it (a held rotor between two opposing store-fed jets whose stronger store empties) and the missing observation (an island-discard report on the diagnostics read).
- Decided 19 December 2026 by the coordinator under owner delegation (review round 2, Low item 1) — **the no-blade-impulse clause is a Run**: `RotaryCaptureRowTests.ACartsRecoilEndsWhenItsJetNoLongerReachesTheRotor`, the receding cart rig from 2 m at 3 m/s, both declaration orders: precondition, the jet pushed the cart more than 0.1 N·s by tick 130 (the rotor leaves the 5 m reach at tick 120); from tick 130 to 180 the cart's momentum changes as the no-jet control's within 0.02 N·s (a stale record would push about 0.09 N·s). `CartRecoil` gains its `from` tick and its `jet` switch for this. The coordinator expected +1 case; it is +2, one per declaration order, as the other cart Runs. Replaced after the merge (below): it could not fail.
- Decided 19 December 2026 by the coordinator under owner delegation (blind review of `e33cd068`, triage R4) — **the receding-cart Run is replaced by a resumption Run**: once the rotor leaves the jet's reach the capture's branches rebuild with none, so `CaptureReactions.Impulses` writes nothing and a kept record would have nothing to push; the receding Run could not fail. A kept record shows only when a jet resumes, in the first substep with driving branches after one that emitted no row. `ACartsRecoilEndsWhenItsJetNoLongerReachesTheRotor` (2 cases) is deleted with `CartRecoil`'s `from` and `jet`; `RotaryCaptureRowTests.AResumedJetsRecoilStartsOneSubstepAfterIt` (2 cases, both declaration orders) runs the one-tick rig held at 0 rad/s with its jet fed through a supply route, the source held on for ticks 1-10, off for 11-15 and on from 16 (the harness's held source-enable run control, composed each tick): precondition, the cart gains no momentum over ticks 11-15 within ±1 mN·s; asserted, tick 16 adds the fresh jet's 12.5 mN·s within ±2 mN·s (a kept record gives 16.7). The rig's `CartRig` is split from `CartRecoil`, and `LawScene.ElectricalAirflow` takes an optional power rating. The jet is rated 20 W, twice the 10 W it delivers: rated at 10 W its lane is all offered to the capture row, the reaction pair has no budget and the nozzle does not recoil at all (reported to the coordinator as an engine finding: an exactly rated electrically fed jet gets no reaction from a capture). Net cases: 0.
- Decided 19 December 2026 by the coordinator under owner delegation (review round 2, Low item 2) — **`#kernel-branch-reachability`**: C's three exceptions (DriveInRestitutionGroup 2 cases, the FrictionBound Theory 4 cases, the target-flip test 1 case) are appended to lane B's entry in C's merge with main, each with its no-Run reason and the condition that turns it into a Run; every citation of the anchor resolves at the merged SHA (run log E11).

## Review Triage Log

Review round 1 on `529d2a45` (two independent reviewers; no production defect in the deletions; failed on test findings). Every finding was fixed in one batch; the decisions are in the Spec Change Log.

| # | Finding | Grade | Resolution |
|---|---|---|---|
| 1 | Reused engines in `WorkshopPhysicsLawHollowTests:101` and `WorkshopPhysicsLawRestitutionTests:632`; `LawWorld.Step` still accepted an engine | high | fixed: no reuse path; `Step(…, prepare)` constructs its engine; every caller updated; Hollow's test deleted (covers: `ACylinderRemainsAtRestOnTheFlatTorusEnd(Hz120, false, 17)`, `DeclaredPrismaticDriveTests.AColdDeviceStartsTheFirstRealBallAndResetReplaysItsFirstTick`); Restitution, Recovery and Cylinder tests one Run each, renamed |
| 2 | Reverse rows deleted where order can reach the outcome (`:4651`) | high | fixed: restored with `LawScene.InOrder` in `DriveInRestitutionGroupTests`, `ContactWorkKickTests` (two-store releases, two owners), `RotaryCaptureRowTests` (approaching nozzle: one payer for two dynamic bodies; plus both cart rigs, rotor and driver one island) |
| 3 | Unfailable max-speed checks in `RowKernelLoadRatioTests` | high | fixed: a launch bound of 34.2 m/s on each body's fastest point, halfway from the 4.43 m/s fall to the 64 m/s clamp |
| 4 | ShaftPaidJet bands pinning observed values | high | fixed: each bound halfway to its stated defect |
| 5 | `RestitutionPassTests:110` tolerance | high | fixed: 0.024 m/s, half the gap to 2.952 m/s |
| 6 | `RowLawTests` damper target case | high | fixed: c·h/m = 2, asserted v_T/2 ≤ v ≤ v_T (explicit overshoots to 2 m/s) |
| 7 | FWAR Rest row writing payer fields; Busy-before-GeometryUnresolved missing | high | fixed: Rest row deleted (covers: the joint-held rows firing again after rest; `RestIsCountedFromTheRelease…`); `ADepartingRegionReadsBusyBeforeItsUnresolvedSeat` added as a Run; it exposed the read-model defect, fixed |
| 8 | `RestitutionRunTests` edge-landing tolerance | high | fixed: read through `IslandEnergyEnvelope` |
| 9 | Rule-3 survivors | high | fixed: cited slop literal; TwoWorks split asserted as relations; DriveIn pipeline kept with its reason |
| 10 | Rule-4 survivors | high | fixed: FrictionBound and RollingResistance tolerances as a 5 % Coulomb share (half the gap to a 10 % over-grip); replay allowance half of 5 % of one substep's friction; RotaryCapture cap comparer 0.25 × cap (half the gap to a free row's 1.5 × cap) |
| 11 | PushCap citations | high | fixed in the run log |
| 12 | Stale text | high | fixed: DeviceDiscardRetry citation, DeclaredPrismaticDrive summary and inlined `Observe`, architecture §, epics `:4664` |
| 13 | EF-Incomplete, spent-lane drive | high | fixed: Multi-Domain clause and `RowDebitTests` row deleted; `BudgetResolver.Delivers` kept under the STOP condition (Spec Change Log) |
| 14 | Carried-state owner line | high | recorded in the Spec Change Log |

Review round 2 on `46a9a59a` (both reviewers closed every round-1 finding; the blind reviewer confirmed one new defect), with the coordinator's rulings on the round-1 hand-back.

| # | Finding | Grade | Resolution |
|---|---|---|---|
| N1 | Unfailable clamp checks, `WorkshopPhysicsLawRestitutionTests.cs:685-686` and `WorkshopPhysicsLawCylinderTests.cs:1969` | high | fixed: per-scene launch bounds on speed and spin, halfway from the scene's energy maximum to the clamp (Spec Change Log) |
| R1 | Ruling 1, `Delivers` | — | recorded; no record claimed the case deleted |
| R2 | Ruling 2, mirroring | — | DriveIn and FrictionBound labelled as coordinator exceptions; RotaryCapture's `Solve` test converted to a Run (its path is Run-reached) |
| L1 | Low: the "no row, no blade impulse" clause called unobservable | Low | fixed in the merge: the Run `ACartsRecoilEndsWhenItsJetNoLongerReachesTheRotor` with its precondition and no-jet control; Spec Change Log line corrected; that Run replaced in R4 |
| L2 | Low: `#kernel-branch-reachability` must exist and resolve after the merge | Low | fixed in the merge: C's three exceptions appended to lane B's entry; every citation checked at the merged SHA (run log E11) |
| R3 | Ruling on the target-flip test | — | labelled "reached but not observable" in the merge: the diagnostics read has no discard report |
| R4 | Blind review of `e33cd068`: L1's receding-cart Run cannot fail (no branches past the jet's reach, so nothing to push) | — | fixed: the Run deleted; `AResumedJetsRecoilStartsOneSubstepAfterIt` (source held off and on again; resumed tick 12.5 mN·s, not 16.7) added; contract and epics lines corrected |

## Design Notes

**Element-free design answers.** Behaviour: no gameplay behaviour changes; Reset's player-visible outcome is unchanged (re-admission). Reusable: no primitive added; four `Clear()`s, two `Reset()`s and one ledger clause removed. Declared: nothing. Execution: one fewer call at transport Initialize and at each tick end (`Settle`). Ownership: carried state is owned by the engine instance an admission creates; Reset replaces the instance. Data: no wire, schema or save change. Lifecycle: one Reset path, re-admission. Element names: none added (the solver scan, guard G3, covers `Rows/`).

**Element-free answer for the static named target.** Behaviour: a launcher whose region names a part fixed to the world is admitted and reports `Empty`, as Physics Core §5.5 states, instead of refusing the construction. Reusable: the shared target-set membership rule, which names no family: a target set's members are dynamic bodies, so a set naming a static body has none. Declared: nothing new; the region's existing `BodyTargetSet`. No element identity, branch, mode or flag is read.

**Engineering rules.** E4 (lifecycle) and E5 (forward-only replacement): each deletion leaves one path, evidenced by the Reset phase above and by a zero-hit search for the deleted members; no shim or alias. E7 (testing guidance) and E8 (scope) apply; E9 runs (whole tree). E1–E3 and E6 not applicable.

**Consequence for `#law-harness-supply-per-tick`.** With G_rem gone, a grant lane cannot run dry within a tick; its spent-lane reasoning is that slice's to revisit (reported to the coordinator, not edited here).

## Verification

Executor: the implementation owner. Evidence under `.tools/tqc-c-evidence/`.
- Maintainability gate: `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root <root>` — PASS, 0 violations, both canaries, `Coupling dependencies:`.
- Registration check: one test file deleted (`AirflowStepLoopTests.cs`), none added.
- Deleted-name search across live documents: only archives, run logs and historical artifacts match (run log E5).
- `git add -N`; `git diff --check 7fe5f8b4` — clean.
- One full local round per the [local test authority](../../docs/delivery-workflow.md#local-test-authority) under `caffeinate -i` — 0 failed, `Skipped: 0`, counts as C6.

### Acceptance-to-test table

| Row | Test or check | Run |
|---|---|---|
| C1 | run log E3 | review |
| C2 | Verification Gap layer | review |
| C3 | search (run log E5); `DeviceDiscardRetryTests.ADiscardedTickLeavesNoCarriedStateInItsRetry` | full round |
| C4 | `DriveRequestSplitTests`, `DriveLedgerGrantTests` | full round |
| C5 | `RowKernelLoadRatioTests.AKnobOnItsStopHoldsARopeHungLoadAtTheAccurateRatioWithinJointRestError` (2047 rows); `FiniteWorkActuatorRowTests.ARequestReadsTheFirstResultThatApplies`, `.ARefusedRequestLivesOnlyForItsSubstep`; `ContactWorkKickTests.TwoReleasesOnOneStoreSplitItsBalanceAmongTheReleasesThatClose`; `RestitutionPassTests.ABounceSharedThroughANonBouncingContactKeepsItsGroupsStartingEnergyAndNoMore` | affected run E4 (640 passed); full round |
| C6 | full local round | 0 failed, `Skipped: 0`; 8,174 / 9,028 on 46a9a59a (−114 / −114; run log E9); E10 adds one case and the merge two (E11); on the merged SHA, predicted 8,158 / 9,012 with main's 8,269 / 9,123 |
| C7 | maintainability gate | PASS, 0 violations, both canaries (run log E6) |

## Publication receipt — 19 December 2026

- SnapshotApproval: independent Pass on `aac45b0cf478a4249c09ac1ce0a1284dacc3322c` (triage R4 on the merge `e33cd068` of `e3509aaf` with origin/main `53b8c194`); both reviewers closed their findings, no blockers.
- Before the push, `git ls-remote origin refs/heads/main` returned `53b8c194367b9a36c8bb45791820629b67d3e827`; fast-forwarded `origin/main` `53b8c194..aac45b0c` by SHA; after it, `git ls-remote origin refs/heads/main` returned `aac45b0cf478a4249c09ac1ce0a1284dacc3322c`.
- Full round on `aac45b0c` (run log E13): 8,158/374/332/131/17 = 9,012 passed, 0 failed, `Skipped: 0` (main `53b8c194` 8,269/9,123, net −111); compiler proof 0 warnings, 0 errors; maintainability gate PASS; `git diff --check origin/main` clean. Hook 151/151.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October). Browser qualification stays pending until the post-catalogue E2E phase.

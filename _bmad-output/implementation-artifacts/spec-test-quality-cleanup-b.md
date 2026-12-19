---
title: 'test-quality-cleanup B: the ten built-view kernel classes brought to Runs'
type: 'refactor'
created: '2026-12-19'
status: 'done'
baseline_revision: '7fe5f8b459775981c4781c0116397307a6a40e53'
review_loop_iteration: 1
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad-output/implementation-artifacts/deferred-work.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: ['multiple-goals']
deferred: []
---

# test-quality-cleanup, sub-slice B

Sprint key `test-quality-cleanup` ([scope](deferred-work.md#test-quality-cleanup); split D1 of [sub-slice A's contract](spec-test-quality-cleanup-a.md)). Run log: `run-logs/spec-test-quality-cleanup-b.md`. Worktree `lane-tqc-b`, branch `tqc-b`, from published main `7fe5f8b4`. A parallel lane (`law-harness-supply-per-tick`) changes `LawWorld.Inputs`/`Closing`; this candidate leaves neither file with a call to either (grep: 0). It deletes and adds whole methods in `RowAssemblyTests` and also changes that file's usings and class summary; it rewrites `TransmissionWindowTests` whole. Both are merge-conflict surfaces with that lane, resolved by taking this candidate's version unless that lane changed G4 or G6. `RowAssemblyTests.TwoMotorsOnOneBatterySplitItByTheirRatedPowerNotTheirTargets` steps with `supplied: true` and declares its own `Source` and `Consumer`, so it lies in that lane's change to per-tick supply and is rerun against it at the merge.

<intent-contract>

## Intent

**Problem.** ENGINE-ROW-KERNEL's ten built-view kernel classes test the row kernel on hand-built or captured row and body tables: row counts, pass masks, entry values and replays of captured `.view` files. Compiled Runs now cover most of that behaviour, and the built tests restate production formulas instead of observing what bodies do.

**Approach.** Rewrite each built-view test as a Run of the production engine that asserts an observed relation (rest, a ratio held, a bound not crossed, a control comparison), or delete it under a verified cover (T0). A built test that no Run can stage is a STOP to the coordinator and stays unchanged. Add the four Runs the scope names: the redundant ring, the redundant joints, the tilted cylinder and the stop rule. Delete the captured views and remove guard G4's row-count precondition.

## Boundaries & Constraints

**Always:**
- Tests and the planning records named in Tasks only. No production source change.
- Every deleted test passes T0: the covering assertion's exact `file:line`, the defect the deleted test caught, and why that assertion fails on that defect. If the citation does not hold, the test is kept.
- Assertions state observed behaviour (owner, 16 December 2026). Expected values are cited literals or envelope values, never production constants or formulas. Every tolerance names its defect and sits within half the predicted gap.
- A hook or committed-world read appears only as a labelled setup precondition ("precondition" in its message) or as the observed quantity itself.
- Reversal cases use `LawScene.InOrder(bool reversed, params Action[] parts)`.
- Net test count goes down.

**Ask First (STOP):** a case that cannot be staged in any Run; a choice that cuts acceptance; a production change.

**Never:** a no-Run reason written into code by the implementer; skipped tests; hash assertions; a new `world.Inputs(...)` or `Closing(...)` call site.

## Code Map

- `CuriousContraptions.tests/RowAssemblyTests.cs`: G4 and G6 kept; the row-layout, stop-and-span softness and drive-demand built tests replaced by five Runs (shared-arm ratio, slider past its stop, open stop, slack rope, two motors on one battery); the entry-merge case kept (exception, D19).
- `SubstepPassesTests.cs`, `StoppedSolveTests.cs`, `KernelPostconditionTests.cs`, `RedundantRowFitTests.cs`, `StackedContactSolveTests.cs`, `RowKernelRestTests.cs`, `RowSourceIntakeTests.cs`, `TransmissionWindowTests.cs`, `ContactObservationsTests.cs`: rewritten or trimmed per the disposition table.
- `CuriousContraptions.tests/Fixtures/row-views/`: four of five captured views deleted.
- `_bmad-output/planning-artifacts/epics.md`: the ring case (`:4636`) and the after-Relax case (`:4637`) restated observable-first to match their tests (rest, Joint Rest Error, Temporary Penetration, δ_rest), and G4 (`:4687`) updated.

## Tasks & Acceptance

**Execution:**
- T0. Stop rule for every deletion (table below).
- T1. The four scope Runs: hanging redundant ring (`RowKernelRestTests`), redundant joints (`RedundantRowFitTests`), tilted cylinder (`StackedContactSolveTests`), stop rule (`StoppedSolveTests`).
- T2. Rewrite or delete every other built-view test of the ten classes per the disposition table.
- T3. Delete the captured views no kept test reads; remove G4's `sequences[0].Length > 200` precondition.
- T4. Update `epics.md` for renamed and deleted tests; `deferred-work.md`, `sprint-status.yaml` and `TODO.md` own lines only.

**Acceptance Criteria:**
- B1. Given each deleted test, when its row below is followed, then the cited assertion exists at that line, observes the same quantity and fails on the named defect.
- B2. Given each new or rewritten Run, when read against the [reviewer checklist](../../docs/testing-guidance.md#reviewer-checklist), then items 1–10 hold.
- B3. Given the full local round on the candidate, then 0 failed, `Skipped: 0`, and `CuriousContraptions.tests` and the total each below the baseline (8,288 and 9,142).
- B4. Given the maintainability gate, then PASS.
- B5. Given every owner-delegated exception below, then its test body is kept as at the baseline (the two restored redundant-fit cases with only a shared view helper and a defect-derived tolerance, review round 1), rows deleted from it are covered under T0, and its comment carries the coordinator's reason and its evidence.

## Disposition and cover table

Case counts are executed cases (Fact = 1, each InlineData or MemberData row = 1). Baseline 78 cases in the ten classes; candidate 45.

| Class | Baseline → candidate | Change |
|---|---|---|
| RowAssemblyTests | 16 → 8 | 13 built cases deleted under covers; 5 Run cases added (shared-arm ratio, slider past its stop, open stop, slack rope, two motors on one battery); G4, G6 and the entry-merge case (exception, D19) kept |
| SubstepPassesTests | 10 → 7 | PushOut (1) and Bounce (2) deleted; WarmRolling (3) → ramp Run (2) + turned control (1, exception); WarmFriction (2) → incline Run (1) + turned control (1, exception) |
| StoppedSolveTests | 8 → 2 | captured-stall theories (3 + 3) and face minimiser (1) → fair-scene Run (1); certificate case kept (exception) |
| KernelPostconditionTests | 5 → 3 | after-Relax (2) deleted; NonFinite (3) kept (exception) |
| RedundantRowFitTests | 9 → 11 | built fits (7) → conflicting-joints Run (4) + push-cap Run (1) + whole-scale Run (1) + sliding-lock Run (2); zero-Jacobian (1) → coupled-conflict Run (1), its weighting kept as `TheFitWeightsEachRowByItsInverseStiffness` without the zero-Jacobian row (exception; N2, D20); push-cap Relax row (1) kept (exception) |
| StackedContactSolveTests | 4 → 1 | built solve (4) → falling-cylinder Run (1) |
| RowKernelRestTests | 8 → 2 | built ring (4 + 4) → hanging-ring Run (2) |
| RowSourceIntakeTests | 6 → 6 | zero k/c theory (2) → rotary-capture Run (2); Free refusal (3) kept (exception); warm key kept |
| TransmissionWindowTests | 6 → 2 | credit (3) and ratio impulse (3) → committed-work Run (2) |
| ContactObservationsTests | 6 → 3 | unkicked rows (2) deleted; pose and rotation (2) → one Run (1); kicked rows (2) kept (exception) |

### Deleted cases and their covers (T0)

| Deleted case | Defect it caught | Cover (`file:line`) | Why the cover fails on that defect |
|---|---|---|---|
| RowAssembly `EveryRestingBoxOfTheGridGivesFourNormalRowsAndOneThreeRowFrictionPatch` | a face patch missing its twist row, or its bound not μ = √(μ₁μ₂) times its normal rows | `WorkshopPhysicsLawFrictionTests.cs:62` (combined impulse at μ·N), `:68` (a finite patch dissipates twist); `RowKernelRestRunTests.cs:236-237` (resting cubes do not drift or turn) | without the twist row the spinning box keeps its spin (`:68`); a wrong bound moves the tangent-and-twist impulse off μ·N (`:62`); missing normal rows let resting cubes sink or turn (`:236-237`) |
| RowAssembly `ASphereRollsAboutTwoTangentsALyingCylinderAboutItsAxisAndABoxNotAtAll` | rolling rows on the wrong support (a box face rolling, a cylinder about the wrong axis) or bounded by the wrong C_rr·r | `RollingResistanceTests.cs:240` (the sphere decelerates at the rolling law within 2 %); `WorkshopPhysicsLawCylinderTests.cs:253-256` (the lying cylinder stops by 1.5× the analytic time and rolls on without resistance) | a wrong rolling bound or axis changes the sphere's speed beyond 2 % or the cylinder's stopping time |
| RowAssembly `R5sRotorHingeGivesLocksItsDamperAndItsDriveAndItsPlateHingeLocksAndTwoStops` | a hinge's damper or drive row missing, or a limited hinge without stops | `RowKernelDiagnosticsTests.cs:170` (the rotor at its drive-against-damper 5 rad/s within 10 %); `RowKernelLoadRatioTests.cs:224`, `:239` (the hinged plate never lets the sphere through and seats it within the bound); `TransmissionRowTests.cs:92-94` (continuous hinges turn at their drive's 2 rad/s and hold the train's ratio) | no damper: the rotor runs past 5.5 rad/s; no drive: it stays at 0; missing stops: the wedge plate's hinge (`RowKernelLoadRatioTests.cs:196-197`, limits [0, 2θ], its lower limit the stop at the wedge angle) swings open under the sphere and the sphere passes the apex |
| RowAssembly `ASliderAHingeTwoGearedWheelsAndARopeGiveTheirFamiliesRows` (2) | a declared spring, damper, hinge friction, ratio or rope row missing or wrong | `RowLawTests.cs:88` (spring period), `:127` (damper decay); `RevoluteHingeFrictionTests.cs:68`, `:90`; `TransmissionRowTests.cs:92`; `RopeTests.cs:29`; `DirectionalPrismaticTests.cs:37` | each observes the motion its row produces; a missing row changes the period, decay, held tilt, ratio, hang height or stroke beyond its band |
| RowAssembly `TheShaftPaidRowIsBoundedByShaftTorqueAtRestAndByShaftPowerWhenTurning` | the shaft-paid bound not min(τ_max, P/ω) | `ShaftPaidJetAllowanceTests.cs:72-75`, `:155` | the jet allowance and the held shaft torque move off the torque or power term |
| RowAssembly `ARetainedSliderAndADrivenSurfaceGiveTheirCouplingRows` (2) | the retention coupling's sign, or a missing surface row | `PrismaticRetentionTests.cs:45`, `:54`; `TransmissionRowTests.cs:176` | a flipped coupling never compresses the spring (`:45`) and its accepted energy goes negative (`:54`); a missing surface row leaves the box short of the belt speed (`:176`) |
| RowAssembly `AnUnsuppliedSelfLockingServoHoldsItsCoordinateInPlaceOfItsSpring` (2) | an unsupplied self-locking servo not holding | `DirectionalPrismaticTests.cs:24-25` (holds within its clearance), `:37` (supplied, it strokes) | the hold path is the same `!SupplyClosed` branch (`ServoCommands.cs:72`) for Fixed and Directional selection, so a missing hold row lets the slider leave the clearance |
| RowAssembly `StopsAndSpansChooseTheirSoftnessByTheirGap` | a stop past its gap not pushed back, or pushed back too fast; an open stop or a reachable slack span with no `Speculative` row | new `RowAssemblyTests.ASliderAdmittedPastItsStopReturnsToItAtThePushOutSpeed`, `ASliderFallingOntoItsOpenStopArrivesWithoutPassingIt`, `ALoadFallingOntoItsSlackRopeArrivesWithoutPassingItsLength` | the first observes the return speed and the stop it reaches; in the other two an open stop or slack span with no row leaves the body about 1.3 mm past at the arriving tick's end, against the 0.5 mm bound |
| RowAssembly `DriveRowsDemandTheirRatedPowerFromTheirDeclaredMaximumSpeed` (2) | a drive's demand not its rated power (a revolute drive's from its target, or none) | new `RowAssemblyTests.TwoMotorsOnOneBatterySplitItByTheirRatedPowerNotTheirTargets` (revolute); `DriveRequestSplitTests.cs:55-58`, `:174-178` (prismatic) | a demand from the target splits the battery 6 : 4 (ratio 1.5), not 12 : 20 (0.6, ±0.06); a missing demand starves its motor; the prismatic split ratio and total power move off the rated values |
| SubstepPasses `PushOutMovesPositionsButCommitsNoSpeed` | Push velocity committed | `RowAssemblyTests.cs:166` (a slider pushed out at 0.15 m/s commits under 0.01 m/s); `RedundantRowFitTests.cs:121` (the 20 mm conflict stays at rest) | a committed Push velocity reads 0.15 m/s, above the 0.01 m/s at-rest bound |
| SubstepPasses `ABouncingContactReboundsAtItsRestitutionInOnePostBounceCall` (2) | rebound not at restitution, or a rebound below the threshold | `RestitutionRunTests.cs:98` (leaving velocity within 0.03 of e·v); `WorkshopPhysicsLawRestitutionTests.cs:336-337` (just above the threshold it rebounds at e·v within 1 %; at the threshold it does not rebound); G1, `RowKernelDiagnosticsTests.cs:122`, `:131` (one PostBounce call per landing) | a wrong rebound moves the leaving velocity out of the band; a below-threshold rebound fails `:337`; a per-contact PostBounce invocation fails `:122` |
| SubstepPasses `WarmRollingFollowsItsOwnBlockAcrossSubsteps` (the two 0° rows) | a rolling row starting cold every substep | new `SubstepPassesTests.ABallHeldByItsRollingResistanceOnARampNeitherCreepsNorTurns` | cold rolling leaves the friction torque unopposed in Push; the ball turns about 1 rad per 60 s, past the 2 mm arc bound |
| StoppedSolve captured-stall theories (3 + 3) | a stopped solve launching a part or returning energy | new `StoppedSolveTests.TheFairMovingScenesStoppedSolvesLaunchNoPart` | the Run reaches the same kind of stalls (12, first at tick 193); a launch raises the scene's energy in a tick by hundreds of joules, past the allowance (0.12 J of Launch plus push-out's lift, m·g·v_push ÷ 120 Hz summed over the scene's bodies, D20), and a part kept to its bounds but not its targets sinks past Temporary Penetration |
| StoppedSolve `ANonStoppingSolveReturnsItsFaceMinimiser` | a converged solve not at its minimiser (a residual left) | `RowKernelRestRunTests.cs:236-237`; new `StackedContactSolveTests.AFallingCylinderLandsOnARestingBoxAndTheStackSettles` | a residual moves the resting stack after rest |
| KernelPostcondition `AfterRelaxNoContactRowOfTheEdgeLandingBoxIsLeftApproaching` (2) | a contact left approaching after Relax | `RestitutionRunTests.cs:154-155` | an approaching contact deepens past Temporary Penetration, and past δ_rest at rest |
| RedundantRowFit weld fit, residual (2), lock (2), consistent, push cap (Push row) | the redundant fit off its least-squares point, a wrong residual, a lock fighting contacts, the fit not scaled into its caps | the new Runs in `RedundantRowFitTests`; the fit's 1/K_rr weighting, which those Runs (rows of equal K_rr) cannot see, by the restored built `TheFitWeightsEachRowByItsInverseStiffness` (exception) | rewritten as Runs: midway within a quarter of the conflict, residual within a quarter of the conflict, slide change within the Untouched Motion bound per tick, the push-out bound, and the whole-fit scale at unequal radii (an unscaled fit turns 3.2 times the far cap, against 1.5) |
| StackedContact built solve (4) | the stacked solve not converging | the new falling-cylinder Run | rewritten as a Run: it reaches a small-pivot face (precondition), the solver diagnostics report no stall or work-cap stop, and the stack rests within δ_rest and stays at rest |
| RowKernelRest built ring (4 + 4) | a redundant ring off rest, or its reactions unbalanced | the new hanging-ring Run | rewritten as a Run: at rest, the summed reactions balance each bar's weight |
| RowSourceIntake `ARowSourceRecordWithNoStiffnessOrDampingAddsNoRow` (2: no-row and its `.1f, 1` control) | a zero damper emitted as a rigid row; a damped record not adding its row | new `RowSourceIntakeTests.ARotaryCaptureWithNoDampingAddsNoRowAndLeavesItsRotorTurning` (both rows); `RowSourceIntakeTests.cs:77`, `:83` | a rigid row stops the undamped rotor (it keeps 5 rad/s within 1 %); a damped capture adding no row leaves the control at 5 rad/s, not under 1 rad/s; the warm-key test reads its k = 0, c > 0 rows |
| SubstepPasses `WarmFrictionFollowsItsPatchNormalAcrossAChangeOfClippedFeature` (0° row) | friction warm-keyed by clipped feature | new `SubstepPassesTests.ABoxWhoseClippedFeaturesAlternateStaysHeldOnItsInclineByItsWarmFriction` | with its features changing in over half the substeps, a cold restart at each change creeps the box about 0.2 m in 60 s, past Creep's 2 mm |
| TransmissionWindow `TheWindowCreditsTheEnergyTheCouplingTransferred` (3) and `ARatioRowsImpulseJoinsItsTransmissionsWindowInItsOwnSign` (bilateral, 2) | the window's credit not the transferred energy, or its sign wrong | new `TransmissionWindowTests.TheCommittedWorkIsTheEnergyTheCouplingTransferred` | committed work equals the driven KE within 10 %; a wrong sign or a missing credit misses it |
| TransmissionWindow ratio impulse (NonPositive, 1) | a one-sided coupling's window in the wrong sign | `PrismaticRetentionTests.cs:65` | a window credited in the wrong sign moves the interface mismatch (winding work plus contact work against stored energy plus the head's kinetic energy) off ±max(A, 1 % of U) |
| ContactObservations unkicked point impulse (1) | a point's impulse missing its normal rows | `GasRuntimeTests.cs:65` | the store does not rupture under the contact |
| ContactObservations unkicked window (1) | a body's window missing contact impulses | `PrismaticRetentionTests.cs:656` | contact work leaves the head's kinetic energy by more than 5 mJ |
| ContactObservations pose and tick rotation (2) | a substep-start pose or tick rotation from the wrong state | new `ContactObservationsTests.AFallingSpinningBoxsMotionRecordFollowsItsTrajectoryAndItTurnsAtItsSpin` | the mid-tick sample leaves the chord midpoint by more than 5 mm, or the turn leaves 2 rad by more than 1 % |

### Owner-delegated exceptions (built cases kept; coordinator decisions D6–D8 and review round 1)

Each kept case carries its reason and evidence in its comment, labelled "Owner-delegated exception (coordinator, 19 December 2026)". The (c) groups each had one Run staging attempt with a written prediction (run log E6); three groups were reached and rewritten (the warm-friction case, the zero-Jacobian fit row, the no-stiffness-no-damping record). Review round 1 (run log E7) restored three built cases as exceptions after their Run attempts: the weighted fit, the push-cap Relax row and the entry merge (the last two labels by the coordinator's rulings, D19). Other changes around the kept cases: `WarmRollingFollowsItsOwnBlockAcrossSubsteps` (3 rows) became the Fact `ARollingRowWhosePatchNormalTurnedStartsCold`, its 10° row only (the two 0° rows covered by the ramp Run); the warm-friction theory kept its 10° row only (its 0° row covered by the new incline Run); the two ContactObservations theories lost their `0f` rows.

| Case | Cases | Kind | Evidence |
|---|---|---|---|
| SubstepPasses `ADiscardedIslandCommitsItsBodiesVelocitiesFromBeforeTheWarmImpulses` | 1 | (b) numerical recovery | admission refuses non-finite input (`PhysicsDeclarationValues.cs:159-161`, `:389-391`); the guard fires only on a mid-Run numerical failure |
| SubstepPasses `ClampTwoAssignsZeroToANonFiniteVelocityAndSpin` | 1 | (b) numerical recovery | as above |
| KernelPostcondition `ANonFiniteInputDiscardsThePassAndChangesNoVelocity` | 3 | (b) numerical recovery | as above |
| StoppedSolve `AnExactSolveThatBreaksTheEnergyCertificateEndsByTheStopRuleAndLaunchesNoPart` | 1 | (a) staged, never reached | fair scene: 12 stalls, 0 certificate stops; R2 for 840 ticks: 96 stalls, 0 certificate stops. Scope deviation accepted (D7): its view `r2-tick414-step3-certificate.view` and `RowViewFixtureFile.cs` stay; `deferred-work.md#energy-certificate-stop-reachability` |
| SubstepPasses `WarmFrictionFollowsItsPatchNormalAcrossAChangeOfClippedFeature` (10° row) | 1 | (c) attempted, defect not observable | a ball over a box edge at 8 m/s turns one pair's patch normal 9.2° in a substep, but a stale warm impulse there changes its motion by under 0.1 % |
| SubstepPasses `ARollingRowWhosePatchNormalTurnedStartsCold` | 1 | (c) attempted, defect not observable | as above: a stale warm rolling impulse changes the ball's 80 rad/s spin by about 0.03 rad/s |
| RowSourceIntake `ABudgetResolvedRecordWithNoBoundSideIsRefused` | 3 | (c) attempted, unreachable | the only producer, `AirflowStep.CaptureRecord` (`AirflowStep.cs:107-117`), always names Upper or Lower; Ω is clamped away from 0 (`RotaryAirflowLaw.cs:54`); `deferred-work.md#kernel-branch-reachability` |
| RedundantRowFit `TheFitWeightsEachRowByItsInverseStiffness` (formerly `ARowThatMovesNothingIsLeftOutOfTheFitAndTheRestAreStillFitted`) | 1 | review round 1, item 4: kept for the 1/K_rr weighting (label coordinator-granted, D19) | every conflicting set the Runs build holds rows of equal K_rr (two joints of one body pair); tolerance 0.003 m/s, inside half the unweighted fit's 0.006 gap (D12); its zero-Jacobian row dropped, since the coupling Run reads it (N2, D20); `deferred-work.md#redundant-fit-whole-scale-reachability` |
| RedundantRowFit `AFitPastItsPushCapStandsUnscaledInRelax` (the baseline push-cap theory's Relax row) | 1 | review round 1, item 2: attempted, not reached | the only equality rows with a finite push cap are joint locks, whose Relax target is 0; a slider falling at 1 m/s onto its stop is stopped by Relax within a tick, but its one-sided stop row never enters the fit; tolerance 0.07 m/s, inside half the gap to the scaled 0.075; same entry |
| ContactObservations kicked rows of the point-impulse and window theories | 2 | (c) attempted, not reached | a retained head driven at 1 m/s into a static launcher's contact work (target 2 m/s) released Passive with no kick, also with the launcher material of `ContactWorkKickTests`; the kicked point impulse's Run consumer is the integrity sample, behind a gas-store bundle |
| RowAssembly `ASecondEntryForABodyIsAddedToItsOneEntry` | 1 | review round 1, item 6: attempted, not reached (coordinator ruling, D19) | every producer of a row's entries read: a revolute from a body to itself is refused at admission ("Invalid revolute declaration."); a contact between two colliders of one body is dropped (`WorkshopPhysicsEngine.Extrusions.cs:34`); a coupling sums its terms per body before adding them (`CouplingRowAssembly.cs:42`); a rotary capture's record joins its admitted hinge's rotor and base (`WorkshopPhysicsEngine.RowAirflow.cs:229-230`); a finite-work release joins its chamber's occupant and frame (`FiniteWorkAdmission.cs:109-111`), and the occupant is never the frame (`WorkshopPhysicsEngine.Chambers.cs:91`); `deferred-work.md#kernel-branch-reachability` |

Total 16 cases.

## Spec Change Log

- D1. Decided 19 Dec 2026 by implementer under owner delegation: the stop-rule Run uses the fair moving scene only; R2 needed 4 minutes for 840 ticks and reached no certificate stop either. Rationale: the fair scene reaches the stalls in 4 s of simulated time.
- D2. Decided 19 Dec 2026 by implementer under owner delegation: the 20 mm redundant conflict is asserted by the push-out speed bound, rest and the residual, not by meeting midway. Rationale: each row's push target is capped before the fit, so a conflict past the cap settles at 1.9/18.1 mm; midway is not the contract there.
- D3. Decided 19 Dec 2026 by implementer under owner delegation: the shared-arm and slider-past-stop Runs sit in `RowAssemblyTests`, the class whose built tests they replace, and call neither `Inputs` nor `Closing`. Rationale: the alternatives, `TransmissionRowTests` and `WorkshopPhysicsLawPrismaticTests`, belong to sub-slices C and D.
- D4. Decided 19 Dec 2026 by implementer under owner delegation: the transmission ratio-1 row is dropped; ratios 3 and −2 cover magnitude and sign. Rationale: at ratio 1 a ratio error is invisible.
- D5. Decided 19 Dec 2026 by implementer under owner delegation: the pose and tick-rotation tests become one Run of a falling, spinning box. Rationale: one scene observes both.
- D6. Decided 19 Dec 2026 by the coordinator under owner delegation: the five non-finite cases stay built as owner-delegated exceptions. Rationale: admission refuses non-finite input, so these numerical-recovery guards fire only on a mid-Run numerical failure, the numerical recovery inside one algorithm that AGENTS.md allows. Each test is labelled with that reason and its evidence lines.
- D7. Decided 19 Dec 2026 by the coordinator under owner delegation: the energy-certificate case stays built with `r2-tick414-step3-certificate.view` and `RowViewFixtureFile.cs`. Scope deviation, accepted: one of the five captured views stays, against the scope's "the captured views and `RowViewFixtureFile` deleted". The entry `deferred-work.md#energy-certificate-stop-reachability`, owned by the engine kernel performance stories, records the stalls without certificate stops; that owner decides whether the stop can be reached or should be deleted, and the view goes with that decision.
- D8. Decided 19 Dec 2026 by the coordinator under owner delegation: the ten reasoned (c) cases are incomplete work, not STOPs. Each group gets one honest Run staging attempt with a prediction; a reached group is rewritten to its Run and its built case deleted under a recorded cover; an unreached group stays built with the attempt and its observation as evidence, labelled an owner-delegated exception. Outcome (run log E6): warm friction (0° row), the zero-Jacobian fit row and the no-stiffness-no-damping record reached and rewritten; the two 10° turned controls, the Free refusal and the kicked rows kept.
- D9. Decided 19 Dec 2026 by implementer under owner delegation: the no-stiffness-no-damping record is staged with a rotary capture of p_max 10⁻³⁷ m/rad and g 10³⁷, whose passive damping quotient underflows to 0. Rationale: these are admitted declarations, and the passive capture damper is the only production record whose hk + c can be 0.
- D10. Decided 19 Dec 2026 by the coordinator under owner delegation (review round 1, item 2): per-row capping of Push targets is the design (Physics Core §7, Push-Out Speed: the cap bounds each row's Push target, not the Push face). The 20 mm conflict's 1.9/18.1 mm settle is permitted, not a product defect, so D2 stands; the large-conflict case asserts per-tick travel within v_push over the tick, rest and the residual, and midway only for in-cap conflicts.
- D11. Decided 19 Dec 2026 by the coordinator under owner delegation (review round 1, item 5): the residual is the named output of the solver diagnostics interface for this Annex case, so it may be asserted; each read is labelled as that interface's output.
- D12. Decided 19 Dec 2026 by implementer under owner delegation: the restored weighted-fit case (now `TheFitWeightsEachRowByItsInverseStiffness`, D20) is asserted within 0.003 m/s, not the suggested 0.005. Rationale: the weighting must stay covered; the unweighted fit gives 0.056 m/s, 0.006 from 0.05, so 0.005 would pass it and 0.003 sits inside half that gap (it also excludes the first row's 0.04).
- D13. Decided 19 Dec 2026 by implementer under owner delegation: the whole-fit scale is staged as an angular conflict of two revolutes at unequal Joint Rest Error radii (0.173 and 1.109 m), where the fit of a capped near row and an idle far row passes the far row's cap; per-tick turn within 1.5 times the far cap. Rationale: linear rows share one cap (v_push), so only angular rows of different radii give one fit two caps; observed 1.07 mrad per tick against a 1.13 mrad cap, unscaled 3.6.
- D14. Decided 19 Dec 2026 by implementer under owner delegation: the fair-scene Run bounds the scene's per-tick rise in kinetic plus potential energy by ½ m_min v_L² (0.12 J), with inertia by shape from the scene declaration, and each body's lowest point (a sphere's centre less its radius, a box's lowest turned corner) by Temporary Penetration below its lane's top face, in the lane's frame, for a body above the lane's mid-plane and within its footprint, or below the floor for any other body. Rationale: the per-body speed-gain alternative was probed and fails without a defect: collisions pass speed between bodies, 0.58 m/s at tick 191 against Launch's 0.49; a centre-height bound misses a box resting on a corner, whose centre stands about 0.17 m up.
- D15. Decided 19 Dec 2026 by implementer under owner delegation: the open-stop and slack-rope Runs start 7 mm short of contact at 1 m/s, so the arrival falls in a tick's fourth substep. Rationale: a body with no row there stands 1.3 mm past at the tick's end; with a 1 mm gap the arrival falls in the first substep and the push-out returns the body before the tick ends, hiding the defect from tick observations.
- D16. Decided 19 Dec 2026 by implementer under owner delegation: the open-stop, slack-rope and two-motor Runs sit in `RowAssemblyTests` with the built tests they replace, as D3; none calls `Inputs` or `Closing`.
- D17. Decided 19 Dec 2026 by implementer under owner delegation: the falling cylinder's tilt-0 control is removed. Rationale: the upright cylinder also lands on a tilted normal (2.2·10⁻⁴ rad; the tilted one 2.8·10⁻³), so it names no distinct defect.
- D18. Decided 19 Dec 2026 by the coordinator under owner delegation: the retention contact-work observation from P5 (−12.75 J against ΔKE −0.25 J) is recorded as `deferred-work.md#retention-contact-work-accounting`, owned by the successor of `engine-drive-source-settlement` in the engine queue, and not investigated in this slice.
- D19. Decided 19 Dec 2026 by the coordinator under owner delegation: review round 1's item 6, the row table's entry merge, is an owner-delegated exception on the implementer's producer survey (no Run reaches `RowTable.AddEntry`'s merge), labelled as the others are and cited to `deferred-work.md#kernel-branch-reachability`, whose owner, the engine kernel stories, decides whether the merge is deleted; item 4's exception label on the weighted-fit case, written by the implementer, is granted. Result: 16 exceptions, 0 STOPs.
- D20. Decided 19 Dec 2026 by the coordinator under owner delegation, on the narrow recheck of the amended candidate: N2, the weighted-fit case's zero-Jacobian row (0.5, 0) duplicates `ACouplingThatMovesNothingIsLeftOutOfTheFitAndTheConflictingJointsStillMeetMidway`, so it is dropped and the case renamed `TheFitWeightsEachRowByItsInverseStiffness` for the weighting it guards (still 0.05 within 0.003 m/s; case count unchanged); N1, the fair scene's energy bound adds Push's position-only recovery, which the design allows: m·g·v_push ÷ 120 Hz per body (0.049 J at 4 kg), summed over every dynamic body, because which bodies recover in a tick is not observed in the Run, so a correct kernel cannot fail it; a launch at 38.5 m/s (741 J) still far exceeds it.

## Review Triage Log

Review round 1 on `3e7f8aec` (two reviewers, relayed by the coordinator on 19 December 2026): test-only findings, no product defect and no forward-only or element-free finding. Every item confirmed and fixed in this candidate; run log E7 records each fix and its observation.

| # | Finding | Fix |
|---|---|---|
| 1 | redundant-fit residual tolerances at half the conflict pass a residual of 0 | tightened to a quarter (0.75 mm, 1.5 mrad), comment corrected; a missing or wrong-measure residual misses by half the conflict |
| 2 | D2's failure note needs both caps removed; the whole-fit scale's cover was lost | note rewritten with each assertion's defect (D10); new Run `AFitPastItsFarJointsCapTurnsThePartNoFasterThanThatCap` (D13); the Relax half unreached, its built row restored as an exception with `#redundant-fit-whole-scale-reachability`; class summary corrected |
| 3 | slide tolerance about 250 times too tight; `deepest <= RestDepth` cannot fail | per-tick slide change within the Untouched Motion bound, as the comment states; the depth assertion deleted |
| 4 | the weighted-fit case's tolerance justified by f32 rounding | 0.003 m/s from the unweighted fit's gap (D12); the case restored beside the zero-Jacobian Run |
| 5 | diagnostics residual reads unlabelled | labelled as the solver diagnostics interface's output (D11) |
| 6 | the entry-merge cover never reaches `RowTable.AddEntry`'s merge; the ratio Run's reversed row catches nothing distinct | self-joint attempt refused at admission and every other entry producer read; built case restored and labelled an exception by the coordinator's ruling (D19), cited to `#kernel-branch-reachability`; reversed row dropped |
| 7 | no cover fails on a missing `Speculative` stop or span row | Runs `ASliderFallingOntoItsOpenStopArrivesWithoutPassingIt` and `ALoadFallingOntoItsSlackRopeArrivesWithoutPassingItsLength` (D15) |
| 8 | the stop-rule Run lacks a sinking check; its scene-wide speed bound is loose; its precondition depends on stalls | per-tick energy no-gain within 0.12 J plus push-out's lift (D20) and a per-tick depth check of each body's lowest point (a sphere's centre less its radius, a box's lowest turned corner) against Temporary Penetration, in its lane's frame or on the floor (D14); the precondition's dependence recorded, with the move to the reachability entry |
| 9 | the revolute half of the drive-demand case uncovered | Run `TwoMotorsOnOneBatterySplitItByTheirRatedPowerNotTheirTargets` |
| 10 | the cylinder Run lacks a small-pivot precondition, a predicted defect value and a distinct control; convergence no longer asserted | landing-normal precondition, a tilt of at least 10⁻⁴ rad (the low end of the class summary's "few 10⁻⁴" pivots; the first prediction, 10⁻⁴ to 10⁻³, missed the observed 2.8·10⁻³, and the upper bound is dropped rather than widened to fit); failure note with v_push; tilt-0 control removed, since the upright cylinder (2.2·10⁻⁴) meets the precondition too (D17); stalls and work-cap stops asserted as diagnostics output |
| 11 | the slider Run's 1 % tolerance justified by f32 rounding | 1.5 times v_push over the tick, against the 26 mm an uncapped correction moves it |
| 12 | NonPositive window-sign cover cited at `:54` | `PrismaticRetentionTests.cs:65` |
| 13 | epics `:4636`/`:4637` state J·v and 1 %·m·g·h | restated observable-first |
| 14 | sprint-status line contradicts itself | "sub-slices C–E follow" |

## Verification

- Build with compiler logs, 0 warnings; maintainability gate; `git diff --check 7fe5f8b4`; full local round (run log).

### Acceptance-to-test table

| Acceptance | Test or check |
|---|---|
| B1 | the T0 table above |
| B2 | the new Runs (Code Map) |
| B3 | run log, full round |
| B4 | run log, maintainability gate |
| B5 | `git diff 7fe5f8b4` on the owner-delegated exceptions, and their comments |

## Publication receipt — 19 December 2026

- SnapshotApproval: independent Pass on `b35501d5ee73736f0027ed0e25a13af56761d9cd` (the merge of `5f51697e` with origin/main `e1a1d23f`), no blockers.
- Before the push, `git ls-remote origin refs/heads/main` returned `e1a1d23f43c5ba5d80d2a32304c9ec8ca0b72a79`; fast-forwarded `origin/main` `e1a1d23f..b35501d5` by SHA; after it, `git ls-remote origin refs/heads/main` returned `b35501d5ee73736f0027ed0e25a13af56761d9cd`.
- Full round on `b35501d5` (run log E11): 8,269/374/332/131/17 = 9,123 passed, 0 failed, `Skipped: 0` (main `e1a1d23f` 8,302/9,156, net −33); compiler proof 0 warnings; maintainability gate PASS; `git diff --check origin/main` clean. Hook 151/151.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October). Browser qualification stays pending until the post-catalogue E2E phase.

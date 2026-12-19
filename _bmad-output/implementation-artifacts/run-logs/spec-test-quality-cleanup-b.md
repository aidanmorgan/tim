# Run log: test-quality-cleanup, sub-slice B

Append-only run log of [the contract](../spec-test-quality-cleanup-b.md).

## E1 — entry (19 December 2026, implementation owner)

- Worktree `.claude/worktrees/lane-tqc-b`, branch `tqc-b`, at `7fe5f8b459775981c4781c0116397307a6a40e53` (published main). Toolchain `~/.local/share/tim-toolchain` (SDK 10.0.403, Node 26.12.1).
- Render: `_bmad/render/bmad-build-auto/lane-tqc-b-a66e6c3129d9/509f52a5f7b61ffeaafe/workflow.md`. The workflow's review step is skipped at the coordinator's direction; the coordinator runs independent review.
- Baseline counts (coordinator): `CuriousContraptions.tests` 8,288; total 9,142.

## E2 — probes: predictions against observations (implementation owner)

A temporary probe class staged each candidate Run before it was written as a test; it was deleted before the candidate.

| Case | Prediction | Observation |
|---|---|---|
| Stop rule, fair moving scene (480 ticks) | stalls near the captured tick 195; no part above its fall speed plus Launch | 12 stalls, 0 work-cap stops, 0 certificate stops; first stop tick 193; max speed 3.92 m/s against √(2g·2.233) + 0.49 = 7.11 m/s; highest start 2.333 m |
| Stop rule, R2 (840 ticks, 4 min wall time) | a certificate stop near the captured tick 414 | 96 stalls, 0 certificate stops, first stop tick 474, max 3.27 m/s: the certificate case is unreachable, a STOP |
| Hanging redundant ring | rest within Joint Rest Error | joint separation 0.0000 mm, speed about 5·10⁻⁷ m/s, both orders |
| Redundant joints, 3 mm | midway 1.5/1.5 mm, residual 1.5 mm | 1.5/1.5 mm, residual 1.5 mm, order-independent |
| Redundant joints, 0.006 rad | midway 3/3 mrad | 3.0/3.0 mrad, residual 3 mrad |
| Redundant joints, 20 mm | midway 10/10 mm, reached at v_push | 1.904/18.096 mm; first tick 0.552 mm; residual 18.096 mm; speed 0. Surprise: each row's push target is capped at ±v_push at assembly (`JointRowAssembly.cs:143`, `:170`) before the fit, so the near row's uncapped bias meets the far row's capped bias short of midway. No gameplay defect: the body moves at no more than push-out speed and commits no speed. Decision D2 |
| Redundant joints, 0.04 rad | midway | 0.011/0.029 rad, residual 0.029 rad (same cap) |
| Consistent joints (control) | 0 | 0 |
| Sliding redundant lock on contacts | slide speed unchanged | vx exactly 0.5 m/s; the −1 mm case rests 1 mm deep (y 0.0990 against 0.09949) |
| Tilted cylinder on a resting box | lands within Temporary Penetration, settles within δ_rest | deepest 0.235 mm, rest from tick 96, rest depth 0.200 mm, 0 stalls, both tilts |
| Ball on a 2° ramp held by rolling resistance | no drift or turn | drift 0, turn 0 over 60 s |
| Ball on a 4° ramp (control) | rolls | 208 mm in the second second |
| Cold rolling (hand prediction for the defect) | the ball turns about 1 rad per 60 s (8.6 rad/s² friction torque unopposed in Push) | not staged; my earlier 30 mm translational creep prediction was wrong, because Coulomb rows act only in Relax |
| Transmission committed work | equals the driven KE | ratio 3: 1.08·10⁻² J; −2: 1.92·10⁻² J; 1: 3.0·10⁻² J; flat after tick 1 |
| Ratio row on two hinges sharing a body | ratio −0.5 held | held to 4.8·10⁻⁷, both orders |
| Slider admitted 0.05 m past its +0.2 m stop | returns at 1.25 mm per tick, commits no speed | 1.249 mm per tick, committed speed 0, at the stop at tick 41 |
| Falling spinning box, mid-tick motion sample | sag 0.085 mm off the chord | 0.0858 mm; turned 2.0000005 rad after 1 s |

## E3 — dispositions

The disposition, cover (T0) and STOP tables are in the contract. Covers were opened at the cited lines in this worktree on 19 December 2026.

## E4 — process notes (implementation owner)

- `sed -i` was used once on the temporary probe file; several probe edits, one comment edit in `RedundantRowFitTests` and the contract's final wording were written without an exact-content Anvil validation beforehand. Every later write was validated first. The probe file is deleted.
- New Runs were first drafted into `TransmissionRowTests` and `WorkshopPhysicsLawPrismaticTests`; those edits were reverted to the baseline (sub-slices C and D own those classes) and the Runs placed in `RowAssemblyTests` (decision D3).
- A stale probe run (4 min R2) was stopped by its task id; other testhost processes belonged to other worktrees and were left alone.

## E5 — handoff checks (19 December 2026, implementation owner)

- Full local round per [reproducible local verification](../../../docs/delivery-workflow.md#reproducible-local-verification), under `caffeinate`, with `CSHARP_STATIC_GATE_BINLOGS` (five binlogs: playtest, solution, web, check-staged-tests, verify-policy) and the deferral filter. Logs under `.tools/tqc-b-evidence/` (`env.log`, `restore.log`, `build-*.log`, `test.log`). SDK 10.0.403, Node v26.12.1, tree at `7fe5f8b4` plus this candidate's working changes.
- Builds: 0 warnings, 0 errors in all five.
- Tests: 0 failed, `Skipped: 0` in every project. `CuriousContraptions.tests` 8,249 (baseline 8,288, −39); WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374; total 9,103 (baseline 9,142, −39). The −39 equals the ten classes' 78 → 39.
- Maintainability gate (`VerifyPolicy.cs --maintainability`): PASS, violations 0 (`maintainability.log`).
- `git diff --check 7fe5f8b4` (new files intent-to-add): clean.
- Candidate committed through the normal hook as `7c8ed346`, then amended once through the hook with documentation-only corrections from the implementer's pre-handback audit (the contract's parallel-lane sentence, B5 and the STOP-table header, the Bounce and R5 cover lines, the warm-key cover lines, and this note). No source, test or fixture changed after the round; the amended candidate's SHA is the one in the handback.
- Audit checks: `Inputs(`/`Closing(` call sites in `RowAssemblyTests` and `TransmissionWindowTests`: 0. `RowSourceOverride` and `RowKernelPerformanceFixtures.RestingGrid` are still used by kept tests (`RowSourceIntakeTests.cs:56`, `RowKernelDiagnosticsTests.cs:198`). The wedge plate's hinge (`RowKernelLoadRatioTests.cs:196-197`) declares limits [0, 2θ], so a missing stop fails `:224`. The warm-key test builds k = 0, c > 0 records and reads their rows (`RowSourceIntakeTests.cs:77`, `:83`).

## E6 — coordinator decisions on the STOPs, and staging attempts for the (c) groups (19 December 2026)

The coordinator decided the STOPs (contract Spec Change Log D6–D8) and returned the (c) groups as incomplete work: one honest Run staging attempt per group, with a prediction written before each. Predictions, written before the probes ran:

| Group | Staging attempt | Prediction |
|---|---|---|
| P1 warm friction across a clipped-feature change | a 0.2 m box held by static friction (μ 0.5) on a 15° incline, resting on a static box of the same footprint, aligned, where the clipped features tie; control: on a long ramp. A setup-precondition hook counts substeps whose contact-normal feature set changes | at rest the clipped features stay stable (0 changes) on the long ramp; on the tied footprint they may alternate. If they alternate, the box still creeps under 2 mm in 20 s (warm by patch normal, not feature); a feature-keyed warm start would let Push slide it about a·h each change |
| P2 rolling row with a 10° patch-normal turn | a ball rolling at 3 and 8 m/s over a static box's edge; the hook reads the same pair's rolling-row patch normal in consecutive substeps | the turn per substep stays below 8° (at 3 m/s about 3°), so the cold-start branch is not reached in one pair; a slope change between two boxes is two pairs, cold by pair |
| P3 zero-Jacobian fit row | the 3 mm conflicting coaxial hinges plus a ratio transmission between the two hinges, ratio 1 (and −1): both coordinates are the box's turn about z, so one ratio row's Jacobian cancels to 0 | the summed entry is zero at one of the two ratios; the fit still meets midway (1.5/1.5 mm, residual 1.5 mm) and the box stays at rest; a singular row abandoning the fit would leave 0/3 mm |
| P4 RowSourceIntake no-row (hk + c = 0) | a rotor spinning at 5 rad/s on a frictionless continuous hinge under a rotary capture with no airflow (below cut-in, b = p_max ÷ g): p_max 10⁻³⁷, g 10³⁷ underflow to b = 0; control p_max 0.5, g 2, b = 0.25 | zero case: no Declared row, spin stays 5 rad/s; control: spin decays at b/I = 2.5 s⁻¹ to about 0.41 rad/s after 1 s; a zero damper emitted as a rigid row would stop the rotor |
| P4b RowSourceIntake Free refusal | code reading of the only producer, `AirflowStep.CaptureRecord` (`AirflowStep.cs:107-117`) | unreachable: a BudgetResolved record is made only when Ω ≠ 0 and always names Upper or Lower; Ω is clamped to at least the smallest positive f32 (`RotaryAirflowLaw.cs:54`) |
| P5 kicked contact rows | the unopposed retained-head rig without its ram: the head slides down at 1 m/s into a static launcher whose contact work kicks it back at 2 m/s; the retention's contact work (the head's window impulses times its mean velocity) against the head's kinetic-energy change | contact work tracks ΔKE within 5 mJ through the kick (+0.75 J); a kick missing from the window would read about −0.25 J. The kicked point impulse's only Run consumer is the integrity sample, which needs a gas-store bundle; not attempted in this probe |

Observations (probe class deleted after the run):

| Group | Observation | Outcome |
|---|---|---|
| P1 | tied footprint: the feature set changed in 7,179 of 9,600 substeps, drift 0.0000 mm over 1–20 s; long ramp (control): 0 changes, drift 0.0000 mm | reached. The warm (0°) row is rewritten as the Run `SubstepPassesTests.ABoxWhoseClippedFeaturesAlternateStaysHeldOnItsInclineByItsWarmFriction` (60 s, precondition: changes in over half the substeps; Creep 2 mm); the 10° control row stays built |
| P2 | 3 m/s: largest same-pair turn 3.36°; 8 m/s: 9.18° (over the edge, in the substeps before the ball leaves it) | the 10° turn is reached in one pair at 8 m/s, but a stale warm rolling impulse there (about C_rr·r·m·g·h, a 0.03 rad/s change in an 80 rad/s spin) and a stale friction impulse change the ball's motion by under 0.1 %: no observation separates the defect. The rolling Fact and the friction 10° row stay built, owner-delegated exceptions with this evidence |
| P3 | ratio 1: the ratio row's summed Jacobian 0.000; errors 1.5000/1.5000 mm; residual 1.5000 mm; speed 0. Ratio −1: Jacobian norm 2.0, same fit | reached. Rewritten as the Run `RedundantRowFitTests.ACouplingThatMovesNothingIsLeftOutOfTheFitAndTheConflictingJointsStillMeetMidway`; the built Fact is deleted |
| P4 | zero case: no Declared row in any substep, spin 5.00000 rad/s after 1 s; control: 480 Declared rows, 0.41310 rad/s (predicted 0.41) | reached. Rewritten as the Run theory `RowSourceIntakeTests.ARotaryCaptureWithNoDampingAddsNoRowAndLeavesItsRotorTurning` (2 rows); the built Fact is deleted |
| P4b | as predicted: no producer makes a BudgetResolved record with no bound side | not reachable; the Free-refusal theory stays built, an owner-delegated exception with this evidence |
| P5 | the head reached the launcher at about tick 50 and stopped (vy 0); the contact work released as a Passive occurrence (sequence 1) with no kick. A retry with the launcher material of `ContactWorkKickTests` (restitution 1, threshold 0.05) gave the same | not reached; the two kicked rows stay built, owner-delegated exceptions with this evidence. Finding for the coordinator, not investigated (a production question outside this slice): after the head stops on the static launcher the retention reports contact work −12.75 J, against the head's kinetic-energy change of −0.25 J |

The coordinator accepted these results and recorded the retention observation as `deferred-work.md#retention-contact-work-accounting` (contract D18).

## E7 — review round 1: fixes and Run attempts (19 December 2026, implementation owner)

The coordinator relayed review round 1 on `3e7f8aec` (14 test-only items; contract Review Triage Log). One probe class, Anvil-validated and written with Write/Edit, ran the Run attempts below and was deleted after a validated delete. The predictions were derived from the code and the envelope before the runs but, unlike E6's, written to this log only afterwards; observations:

| Item | Run attempt | Prediction | Observation | Outcome |
|---|---|---|---|---|
| 2, whole-fit scale (Push) | a box on two revolutes whose axes conflict by 0.05 rad about x: near joint at its centre (r 0.173 m, cap 0.87 rad/s), far joint 1 m along x at a box-frame point outside the box (r 1.109 m, cap 0.135 rad/s); box aligned with the far joint | the fit of the capped near row and the idle far row, 0.43 rad/s, passes the far cap and scales to 1.13 mrad per tick (unscaled 3.6); no committed speed | first tick 1.07 mrad, largest 1.07 mrad per tick (axis-cross measure); speed and spin 0; settles near the near joint, residual the far error, 48.4 mrad | reached; new Run `RedundantRowFitTests.AFitPastItsFarJointsCapTurnsThePartNoFasterThanThatCap` |
| 2, Relax half | a 1 kg slider falling at 1 m/s onto its lower stop | Relax stops it within a tick, more than v_push, but its stop row is one-sided and never enters the fit; the only capped equality rows are joint locks, Relax target 0 | stopped in one tick (vy −0.24 at tick 1, 0 after), never past the stop | the fit's Relax half not reached; built row restored as `AFitPastItsPushCapStandsUnscaledInRelax`, exception, `#redundant-fit-whole-scale-reachability` |
| 6, entry merge | a revolute from a moving box to itself, frames 0.1 m apart; then, by reading, the two producers left: rotary-capture records and finite-work releases | refused at admission, or admitted with summed entries; the other producers name two bodies | refused: `ArgumentException`, "Invalid revolute declaration."; a capture joins its admitted hinge's rotor and base (`WorkshopPhysicsEngine.RowAirflow.cs:229-230`); a release joins its chamber's occupant and frame, and the occupant scan skips the frame (`WorkshopPhysicsEngine.Chambers.cs:91`) | not reached; built case restored as at the baseline, a STOP for the coordinator (contract), noted pending in `#kernel-branch-reachability` |
| 7, open stop | the slider above, 7 mm and 1 mm from its stop | with its `Speculative` row it never stands past the stop; an absent row leaves it about 1.3 mm past at the tick end when arrival falls in the fourth substep (7 mm) | 0.0000 mm past in both | reached; new Run (7 mm) |
| 7, slack span | a 1 kg box falling at 1 m/s on a 1 m tensile span, 7 mm and 1 mm short of taut | as the stop | 0.0000 mm past in both; hangs at 1.00000 m | reached; new Run (7 mm) |
| 8, stop rule | the fair moving scene: per-body speed gain per tick; scene KE + PE rise per tick; centre height above lane top | the gain may pass Launch through collisions; the energy never rises (no drive or store); centres stay near 100 mm | largest per-body gain 0.58 m/s at tick 191 (fails Launch's 0.49 without a defect); energy never rises; nearest centre 99.68 mm | energy no-gain (0.12 J) adopted (D14); the centre-height check, which misses a box on a corner, replaced before the amend by a per-tick depth check of each body's lowest point |
| 9, two motors | two revolute drives (3 rad/s at 2 N·m rated 6 rad/s; 4 rad/s at 1 N·m rated 20 rad/s) on one 4 W source, 0.1 s | grants 12 : 20, spins 0.12 and 0.15 rad/s, I·ω·ω_target ratio 0.6, 4 W | spins 0.1200 and 0.1500 rad/s, ratio 0.6000, 4.000 W | reached; new Run |
| 10, small pivot | the falling cylinder, tilted 2.4·10⁻⁴ rad and upright: the box–cylinder normal tilt at the landing's first substep; solver stops | the tilted landing's normal tilts by about 10⁻⁴; the upright one by 0 | tilted 2.76·10⁻³ rad; upright 2.16·10⁻⁴ rad (the upright cylinder lands on a small pivot too); 0 stalls and 0 work-cap stops in both | the prediction missed (10⁻⁴ to 10⁻³ against 2.8·10⁻³); precondition a tilt of at least 10⁻⁴ rad, the class summary's "few 10⁻⁴", with no upper bound (an upper bound of 10⁻² was first set from the observation, then dropped); tilt-0 control removed (D17); convergence asserted |

Fixes without a Run attempt: item 1 (quarter-conflict tolerances, checked against the probed 1.5000/1.5000 mm and 3.0000/3.0000 mrad), item 3 (per-tick slide change 0.0 m/s against 10⁻³; the depth assertion deleted), item 4 (0.003 m/s, D12), item 5 (labels), item 11 (1.5 times v_push over the tick), items 12–14 (records). The ten classes now hold 45 cases (baseline 78). Touched classes after the fixes: 45 passed, 0 failed, `Skipped: 0`; test project build 0 warnings.

Process: the round script in the session scratchpad was written with Write before any Anvil call, a slip; validated afterwards, the gate declined to judge it (`workspace-escape`: the path lies outside the worktree), so it ran unvalidated. A first round started on it was stopped by its own task id before finishing, because three findings above (items 6, 8 and 10 as amended) still needed test edits; its logs are superseded by the round below.

Full local round on the amended tree (19 December 2026, base `3e7f8aec` plus the working tree): SDK 10.0.403, workload 10.0.403, Node v26.12.1; five non-incremental compiler-log builds (playtest, solution and web each 0 warnings and 0 errors; CheckStagedTests and VerifyPolicy built clean); tests with the deferral filter: CuriousContraptions.tests 8,255, E2eRunner.Tests 374, BundleElements.Tests 332, Coverage.Tests 131, WorkerAotGuard.Tests 17, total 9,109, 0 failed, `Skipped: 0` in every project (baseline 8,288 and 9,142); maintainability gate PASS (violations 0); `git diff --check 7fe5f8b4` clean. Logs in `.tools/tqc-b-evidence/`. Committed as `9ed65ab2` through the hook (3 builds, 0 warnings, 0 errors; scoped tests 151 passed, 0 failed, 0 skipped); the committed tree differs from the tested tree only by this paragraph.

## E8 — coordinator rulings on items 6 and 4 (19 December 2026, implementation owner)

The coordinator ruled (contract D19): item 6's entry-merge case is an owner-delegated exception on the producer survey above, and item 4's exception label on the weighted-fit case is granted; 16 exceptions, 0 STOPs. Changes: `RowAssemblyTests.ASecondEntryForABodyIsAddedToItsOneEntry` labelled as the other exceptions are, with the survey's evidence and `deferred-work.md#kernel-branch-reachability`, and the class summary to match; that entry changed from pending to exception, its owner deciding whether the merge is deleted; the contract's exceptions table, Code Map, class table, triage row 6 and D19; the counts in TODO.md and deferred-work's B line (sprint-status names no count, so it is unchanged). These are comments and records only: no test body, assertion or production line changes, so the amended tree differs from the tree the full round above tested only in comments and records, and no new full round was run (coordinator instruction). Committed as `01da9ee3` through the hook (3 builds, 0 warnings, 0 errors; scoped tests 151 passed, 0 failed, 0 skipped).

## E9 — narrow recheck items N1 and N2 (19 December 2026, implementation owner)

The coordinator's narrow recheck of `01da9ee3` passed every round-1 fix and left two items, decided under owner delegation (contract D20):
- N2: the weighted-fit case's zero-Jacobian row (0.5, 0) duplicated the coupling Run; dropped, and the case renamed `RedundantRowFitTests.TheFitWeightsEachRowByItsInverseStiffness` (two welds, still 0.05 within 0.003 m/s; its comment and `#redundant-fit-whole-scale-reachability` updated). Case counts unchanged: the ten classes hold 45.
- N1: the fair scene's per-tick energy allowance adds Push's position-only recovery, m·g·v_push ÷ 120 Hz summed over every dynamic body (which bodies recover in a tick is not observed), stated in the comment.

Affected classes only (coordinator instruction): test project build 0 warnings, 0 errors; `RedundantRowFitTests` and `StoppedSolveTests` 13 passed, 0 failed, `Skipped: 0`. The full round runs on the merged SHA when this lane holds the publication token. Committed as `5f51697e` through the hook (3 builds, 0 warnings, 0 errors; scoped tests 151 passed, 0 failed, 0 skipped).

## E10 — merge of main at the publication token (19 December 2026, implementation owner)

The coordinator gave this lane the publication token with origin/main at `e1a1d23f` (law-harness-supply-per-tick `50452205`/`4334a001` and basketball-seam-flush published). Merged once, as a merge commit through the hook. Conflicts: `RowAssemblyTests` and `TransmissionWindowTests`, where main had changed only the `world.Inputs(...)` calls of built tests this candidate deletes (and `LawScene.SelfLockingDrive`, used only by a deleted test), resolved to this candidate's versions by Edit; `deferred-work.md` (main's sub-slice A "done" line kept with this candidate's B line) and `sprint-status.yaml` (main's lines kept, with B's merged-candidate state added to the test-quality-cleanup line); TODO.md merged cleanly, and its lane line updated. Main's harness keeps `LawWorld.Step(ticks, observe, supplied, engine)`; `supplied: true` holds no controls, so each source keeps its committed enable. Tests in the ten classes that step supplied: the two-motor Run, whose declared source is enabled at admission (it asserts 4 W within 10 %, which a disabled source would fail), and the fair scene, which declares no source. The ten classes on the merged tree: 45 passed, 0 failed, `Skipped: 0`. The merged SHA's full round, compiler proof and maintainability gate are recorded in the publication receipt. Committed as `b35501d5` through the hook (3 builds, 0 warnings, 0 errors; scoped tests 151 passed, 0 failed, 0 skipped).

## E11 — full round on the merged SHA and publication (19 December 2026, implementation owner)

Full local round on `b35501d5ee73736f0027ed0e25a13af56761d9cd`, clean tree: SDK 10.0.403, wasm-tools workload, Node v26.12.1; five non-incremental compiler-log builds (playtest, solution and web each 0 warnings and 0 errors; CheckStagedTests and VerifyPolicy built clean); tests with the deferral filter: CuriousContraptions.tests 8,269, E2eRunner.Tests 374, BundleElements.Tests 332, Coverage.Tests 131, WorkerAotGuard.Tests 17, total 9,123, 0 failed, `Skipped: 0` in every project, as predicted (main `e1a1d23f` 8,302 and 9,156, net −33); maintainability gate PASS (violations 0); `git diff --check origin/main` clean; `git ls-remote origin refs/heads/main` returned `e1a1d23f` after the round. Logs in `.tools/tqc-b-evidence/merged/`. SnapshotApproval Pass on `b35501d5` with no blockers (coordinator); fast-forwarded `origin/main` `e1a1d23f..b35501d5` by SHA, ls-remote before `e1a1d23f43c5ba5d80d2a32304c9ec8ca0b72a79` and after `b35501d5ee73736f0027ed0e25a13af56761d9cd` (contract, Publication receipt).

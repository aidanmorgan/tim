# Run log: basketball-seam-flush

Contract: [spec-basketball-seam-flush.md](../spec-basketball-seam-flush.md). Baseline `7fe5f8b4`. Worktree lane `lane-basketball-seam-flush`, branch `basketball-seam-flush`. Review step skipped by instruction; the coordinator runs independent review.

## Session environment

- node v26.12.1. dotnet 10.0.403 (global.json 10.0.403, rollForward latestFeature). wasm-tools manifests 10.0.114/10.0.100 for SDK band 10.0.400. Restore OK.
- BMAD preflight: `VerifyPolicy --bmad-check --route Auto` found 0 structural findings. Its semantic conditions (blind-hunter, edge-case-hunter, intent-alignment) depend on the review tier; this slice is engine tier.

## Commands and observations

Evidence lives under `.tools/basketball-seam-flush-evidence/`, which is not committed.

1. **Discovery build** after the scene change (`build-discovery.log`).
   - `dotnet build CuriousContraptions.slnx -c Debug --no-restore` exited 0 with 0 warnings and 0 errors.
   - The regenerated bundle has one Sphere and no Torus for `ball`.
2. **Discovery test run** (`discovery.log`, `discovery/discovery.trx`) on the scene change before any test edits.
   - Result: Failed 40, Passed 8,248, Skipped 0, Total 8,288.
   - 11 of the 40 are static-gate tests that need binlogs (`CSharpStaticGateTests` ×9, `WireSchemaGuards` ×2, `GameFloatGuardTests` ×1), expected without `CSHARP_STATIC_GATE_BINLOGS`.
   - The rest depend on the seam.
3. **Affected run** after the edits (`affected.log`), covering 22 classes.
   - Prediction: all pass.
   - Observed: 788 passed and 2 failed, both `HollowElementTests.ABallDroppedIntoABend…` (45° and 90°). See the predictions table.
4. **Bend repair rerun** (`hollow3.log`) of HollowElementTests, WorkshopWireTests and WorkshopBowlingTests: 135 passed, 0 failed.
5. **Compiler-proof capture and full round:** see "Handoff results".

## Predictions against observations

| Check | Prediction | Observation | Action |
|-------|-----------|-------------|--------|
| Bundle after the scene change | `ball` has one Sphere 0.34 m and no Torus | same | — |
| Discovery: tests failing on the seam | the grep list: collider counts, rearm theory, Conveyor hop oracle, Trampoline near-rail and wall mount, VisibleSolid ball row and rail/panel cases, JoinedPipe, CatalogueIntegration guard, AssignedCompoundFeature seam row, HollowElement union oracle | all of those failed, plus two the "seam" grep missed (they assert a `Torus` count): `WorkshopWireTests.AuthoredCompilerAndWirePreserveRepresentableWideBodyIdentity` (2 colliders) and `WorkshopBowlingTests.BothBallsCompile…` (Torus single) | both updated to the single sphere |
| Trampoline near-rail drop, sphere only | sideways speed stays within ±0.05 m/s by mirror symmetry | passes | — |
| Trampoline wall mount at 2 mm | admitted (the seam overlapped by 8 mm and was refused) | passes | — |
| Conveyor power cut | the ball rolls every tick (slip < 0.02 m/s), so no hop exclusion is needed | passes | — |
| Rearm theory | 0.36 m line; 0.365 m returns count two | passes | — |
| HollowElement bends on the real Run meet the old LawWorld sphere-control bounds | pass | **wrong**: specific energy rose 0.0089 J/kg at one tick (bound 0.00196), and the ball came 0.308276 m from the centreline (bound 0.30999) at tick 77, two ticks after reaching the wall at tick 75 | No gameplay defect established: both are inside the 5 mm art bound. The old sphere control ran in LawWorld and never checked energy; the real Run never had this lower bound. Decision 7 (revised after an advisor check): both of the bend's bounds come from the 5 mm art bound, lift-off at 0.31 − 0.005 m and a per-tick energy allowance of g × 0.005 m. The exit-speed bounds are unchanged. Predicted pass; observed 21 of 21 HollowElementTests passed (`hollow4.log`). The impact gain is reported as an engine observation. |
| Full round count | CuriousContraptions.tests 8,288 → 8,289 (−1 BasketballSeam row, +1 rearm row, +1 printed-seam test); total 9,142 → 9,143 | 8,289 and 9,143, 0 failed, Skipped 0 | — |

## Handoff results

Source tree: HEAD `7fe5f8b4` plus the 40-file candidate diff (`env.log`). The contract and this run log were written before the round. Only this section changed after it.

- **Compiler-proof capture** (docs/delivery-workflow.md#reproducible-local-verification), five binlogs (playtest, solution, web, check-staged-tests, verify-policy) in a physical temp directory outside the checkout. Every build: 0 warnings, 0 errors (`compiler-proof.log`).
- **Full local round** with `CSHARP_STATIC_GATE_BINLOGS` set and the deferred filter (`full-round.log`). Exit 0.
  - WorkerAotGuard.Tests: 17 passed.
  - Coverage.Tests: 131 passed.
  - BundleElements.Tests: 332 passed.
  - E2eRunner.Tests: 374 passed.
  - CuriousContraptions.tests: 8,289 passed.
  - Total: 9,143 passed, 0 failed, Skipped 0. Baseline was 8,288 and 9,142.
- **Maintainability gate** (`maintainability.log`): exit 0.
  - Both canary PASS lines were reported.
  - "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0".
  - Gate PASS, violations=0.
- `git diff --check 7fe5f8b4` was clean, with the new files added through `git add -N`.

**Second round, after the decision 7 revision and the historical-spec pointers** (`env2.log`, `compiler-proof2.log`, `full-round2.log`, `maintainability2.log`). The first candidate commit, `68f9342a`, was amended after this round; the amended tree differs from the round's tree only in this run log.
- Compiler-proof capture: five fresh binlogs; 0 warnings, 0 errors.
- Full round: exit 0. WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, CuriousContraptions.tests 8,289. Total 9,143 passed, 0 failed, Skipped 0.
- Maintainability gate: PASS, with both canary lines and "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0".
- `git diff --check` was clean.

Close note: the candidate is committed through the normal hook. Independent review is pending with the coordinator. Browser qualification is pending until post-catalogue E2E.

## Review round 1 (on `4033e956`, 19 December 2026)

The coordinator's ten findings are triaged in the contract's Review Triage Log. Fixes, in one batch:

1. **Bend and straight-bore energy.** `AssertDissipative` deleted; both read §7 Island Energy through `IslandEnergyEnvelope` (lightest and total mass 1 kg, tick 1/120 s, no sink allowance), contact from geometry (centre ≥ Low from the centreline).
   - Prediction: passes on the bend. The envelope's reference is the energy before the first contact (about 71.14 J on the 90° Run). The impact drops it to about 63.76 J, so the one-tick 0.0089 J/kg rise after it is about 7.4 J under the reference: no transient excess and no sustained excess. The straight bores start in contact, so their reference is sample 0 and they only lose energy: pass.
   - Observed: pass (`r1-affected.log`). **Answer to the 0.0089 J/kg impact gain:** the shared §7 envelope permits it; it is a post-impact recovery well under the pre-contact energy, not an engine defect.
2. **Bend sink.** `farthest ≤ 0.31 + 0.005 + 1e-5 m`. Prediction: pass (observed farthest on the earlier Run about 0.3108 m). Observed: pass.
3. **Bend lift-off.** Derived in the test from the committed state before impact (approach ≤ v_n + (v² ÷ 2.4 + g)·T; e = 0.55 × 0.15; friction 0.3; pull ≥ v_t² ÷ 2.715). Predicted on the 90° Run: approach ≤ 2.86 m/s, rebound ≤ 0.236 m/s, pull ≥ 6.9 m/s², lift ≈ 4.0 mm. Restitution gates on the approach (`SubstepPasses.cs:168`), so the landing at about 0.236 m/s bounces once more at e·v_r ≈ 0.019 m/s, below the 0.1 m/s threshold, and the third contact does not bounce; the window covers both flights, 2·(1 + e)·v_r ÷ pull ≈ 10 ticks. (An advisor check before the amend caught that the first draft covered only the first flight; it passed then by the ceiling's slack.) The observed minimum 0.308276 m (1.7 mm lift, tick 2 after contact) lies inside the window and above 0.31 − 0.004 m; after the window the ball stays ≥ Low. Observed: pass.
4. **LawWorld/device divergence.** Probe (a temporary test, deleted before the commit; `probe.log`) ran the sphere-only 90° bend on both paths.
   - Device: first contact at read 74 (d 0.310207 m), minimum 0.308276 m at read 76, back on the wall at read 79.
   - LawWorld: first sample at or past the wall is read 73 at 0.309796 m, 0.19 mm under Low (0.30999 − 0.309796); minimum 0.308343 m at read 75; back on the wall at read 77.
   - **Cause:** no harness/device mismatch. Both paths rebound about 1.7 mm off the wall. The deleted control's first post-impact sample fell just under Low, so its `touched` flag began only after the rebound. It also built its scene without the ambient loads (no drag): in flight it lost about 0.0008 J per tick against the device's 0.012 J. No deferred entry.
5. **Multi-collider reach.** Baseball rows (line 0.29 m = band reach 0.27 + 0.02) in the rearm theory, renamed `APayloadMustClearItsFarthestColliderBeforeRearmingAndStaticPlaneReadsAreExcluded`: 0.285 m (between the sphere-only line 0.28 and the band line) and 0.28998 m count one; 0.29002 and 0.3 m count two. New `HollowElementTests.ABandedBaseballRollsThroughAPipeWithItsBandInsideTheWall`: the 8,192-sample union oracle on the Baseball in a 10° pipe, against the bore's §7 rolling allowance (min(5 mm, 25 mm) + 1e-5 m), with a band-carried control. Prediction: all pass. Observed: pass.
6. **Trampoline wall mount** reverted to the base `.04f`, its comment restored; the pointer in `spec-10-5-trampoline.md:993` now says the test keeps 2.5 cm. Prediction and observation: pass.
7. **Design rule** stated as the criterion in `hollow-sdf-geometry.md` and `visual-and-ux-design.md`.
8. **Planning lines** updated (EL-223, CAT-016, EL-069, EL-070, EL-071, EL-072, EL-242, EL-191, EL-217, CAT-066). CAT-066's face clearance is 0.26 m from the face, not the review's 0.385 m from the centre plane.
9. **Baseball rationale**: decision 3 and deferred-work corrected; R6 claim removed; ratified; no owner question.
10. **Decision 1**: 24 mm, CAT-001 named as the contract.

Affected run (`r1-affected.log`; HollowElementTests, CompoundPassageBoundaryTests, TrampolineTests): prediction all pass; observed 214 passed, 0 failed, Skipped 0.

Full-round prediction: CuriousContraptions.tests 8,289 → 8,294 (+4 Baseball rearm rows, +1 Baseball bore test); total 9,143 → 9,148; 0 failed, Skipped 0.

First round-1 run (`compiler-proof3.log`, `full-round3.log`, `maintainability3.log`), before the settle-window fix (two-flight window in the bend test): 9,148 passed (CuriousContraptions.tests 8,294), 0 failed, Skipped 0; 0 warnings and errors; maintainability PASS. Superseded by the run below, because the test changed.

HollowElementTests after the fix (`r1b-hollow.log`): 22 passed, 0 failed, Skipped 0.

Round 1 results (`compiler-proof4.log`, `full-round4.log`, `maintainability4.log`), on the working tree that the amended commit records (it differs only in this paragraph):
- Compiler-proof capture: five fresh binlogs (playtest, solution, web, check-staged-tests, verify-policy); 0 warnings, 0 errors.
- Full round with `CSHARP_STATIC_GATE_BINLOGS` and the deferred filter: exit 0. WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, CuriousContraptions.tests 8,294. Total 9,148 passed, 0 failed, Skipped 0, as predicted.
- Maintainability gate: PASS, both canary lines, "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0".
- `git diff --check 7fe5f8b4` clean.

## Merge with main and review round 2 (19 December 2026)

- **Merge.** At the coordinator's publication token, origin/main `4334a001` (law-harness-supply-per-tick published) was merged once: merge commit `fd2d5e6b` through the hook (151 passed). Conflicts only in `TODO.md` and `sprint-status.yaml`, resolved keeping both sides. On `fd2d5e6b`: compiler proof 0 warnings and errors (`merge-compiler-proof.log`); full round 9,156 passed (CuriousContraptions.tests 8,302 = 8,288 + 8 main + 6 this slice), 0 failed, Skipped 0 (`merge-full-round.log`); maintainability PASS (`merge-maintainability.log`); `git diff --check origin/main` clean.
- **Round 2 fixes** (triage in the contract):
  - B1: `EL-191-wall.md:75` moved to the sphere (x = 1.61 m, 0.11 m clear, overlap 0.84 m); the sweep also fixed `EL-058-size-grate.md:71`.
  - N1: the bend test asserts the state before `touch` is the fastest approach so far and above the 0.1 m/s threshold. Prediction: passes on both bends, since the free fall's outward speed grows to the impact (2.54 then 2.67 m/s on the 90° device Run before contact). Observed: HollowElementTests 22 passed, 0 failed (`r2-hollow.log`). The landing after the rebound starts from 0.19 m/s outward, which passes a threshold-only guard and fails this one.
  - N2: item 4 above corrected to 0.19 mm.
  - Records: Code Map, `review_loop_iteration: 1`, sprint-status placement.
- **Round 2 prediction for the full round:** no test added or removed, so 8,302 and 9,156, 0 failed, Skipped 0. The results on the round-2 commit are reported with its SHA (`r2-compiler-proof.log`, `r2-full-round.log`, `r2-maintainability.log`, `r2-diff-check.log`), since a commit cannot record its own SHA.
- **Round 2 results on `e1a1d23f`:** compiler proof 0 warnings and errors; full round 9,156 passed (CuriousContraptions.tests 8,302), 0 failed, Skipped 0, as predicted; maintainability PASS; `git diff --check origin/main` clean; origin/main still `4334a001`.

## Publication and review round 3 (19 December 2026)

- **Publication.** SnapshotApproval Pass on `e1a1d23f`. `git ls-remote origin refs/heads/main` returned `4334a00149cdb0367d7cf096a2afcc5fbab35c2a`; `git push origin e1a1d23f43c5ba5d80d2a32304c9ec8ca0b72a79:refs/heads/main` fast-forwarded `4334a001..e1a1d23f` (`push.log`); ls-remote then returned `e1a1d23f43c5ba5d80d2a32304c9ec8ca0b72a79`. The publication token passed to test-quality-cleanup sub-slice B. Remote CI, Pages and deployment unverified (owner, 29 October).
- **Round 3 follow-up** (one normal commit on `e1a1d23f`; triage in the contract):
  - G1: the bend's `touch` is the sample after the largest outward speed, `before` that peak state; the round-2 guard is deleted. Prediction: on both bends the peak is the last free-fall state (2.67 m/s on the 90° device Run, read 73), so `touch` is read 74, the same sample as before, and every bound passes. Observed: HollowElementTests 22 passed, 0 failed, Skipped 0 (`r3-hollow.log`).
  - G2: `ball.tscn` citations in EL-058 (`:25`), EL-077 and EL-091 (`:35`).
  - H1 (amended in): the peak search stops at the first sample at the wall line, inclusive (device read 74, LawWorld read 77), so the peak stays read 73 (device) and 72 (LawWorld). Prediction: pass. Observed: HollowElementTests 22 passed, 0 failed, Skipped 0 (`r3b-hollow.log`).
  - Records: contract round-3 triage and Publication receipt; TODO, sprint-status and deferred-work state the publication with the follow-up pending.
- No full round on this commit, by the coordinator's instruction: it runs on the merged SHA at the next publication token, with a narrow approval there.

## Follow-up merge (19 December 2026)

- At the coordinator's publication token, origin/main `5286d0ab` (test-quality-cleanup sub-slices B and C published) was merged once into the round-3 commit `1dbf3e10`, as a merge commit through the hook. Conflicts only in `TODO.md` and `sprint-status.yaml`, resolved keeping both sides; `deferred-work.md` merged automatically. Main's harness change (`LawWorld.Step` builds a fresh engine for each Run) touches nothing in this slice: `HollowElementTests` no longer uses LawWorld.
- The merge sets the records to done: sprint-status, deferred-work and the contract status; TODO drops the follow-up-pending note. The follow-up's publication receipt is a placeholder in the contract, recorded after the push.
- Prediction for the full round on the merged SHA: main's counts (CuriousContraptions.tests 8,158, total 9,012) plus this follow-up's net delta of 0 (G1, G2 and H1 add or remove no test), so 8,158 and 9,012, 0 failed, Skipped 0. The results are reported with the merged SHA (`followup-compiler-proof.log`, `followup-full-round.log`, `followup-maintainability.log`, `followup-diff-check.log`).
- **Results on `3490ff09`:** compiler proof 0 warnings and errors; full round 9,012 passed (CuriousContraptions.tests 8,158), 0 failed, Skipped 0, as predicted; maintainability PASS; `git diff --check origin/main` clean.
- **Publication.** SnapshotApproval Pass on `3490ff09`. `git ls-remote origin refs/heads/main` returned `5286d0ab6d84201466c0bc5a3233efa330215b1a`; `git push origin 3490ff09b00d3148a810926007237f6b51a59a83:refs/heads/main` fast-forwarded `5286d0ab..3490ff09` (`followup-push.log`); ls-remote then returned `3490ff09b00d3148a810926007237f6b51a59a83`. Remote CI, Pages and deployment unverified (owner, 29 October). This records commit carries the receipt and is pushed the same way.

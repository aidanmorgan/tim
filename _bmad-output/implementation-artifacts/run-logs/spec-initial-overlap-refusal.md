# Run log: initial-overlap-refusal

Append-only run log of [the contract](../spec-initial-overlap-refusal.md).

## E1 — entry and session environment (13 December 2026, implementation owner)

- Checkout `.claude/worktrees/design-solver-docs`, branch `initial-overlap-refusal` created from `origin/main` `9b8b9183` after `git fetch`; clean at entry.
- Toolchain: `node --version` v26.12.1, `dotnet --version` 10.0.403 (global.json 10.0.403, latestFeature), `wasm-tools` 10.0.114/10.0.100 installed; pinned toolchain under `~/.local/share/tim-toolchain`.
- Policy read from this checkout: `AGENTS.md`, `TODO.md`, `_bmad/custom/bmad-loop-protocol.md`, `_bmad/custom/role-cards.md` (Implementation owner), `docs/testing-guidance.md`, the scope entry `deferred-work.md#initial-overlap-refusal`, Scene Graph & Compilation §1 and §3, Hollow SDF §1.

## E2 — planning and capability probe (implementation owner)

- Placement question settled from the code: the whole engine (`WorkshopCollisionKernels.cs`, `WorkshopHollowKernels.cs`, `WorkshopPhysicsEngine.cs`, `BrowserGpuTransport.cs`, `WorkshopGpuDevice.cs`) is compiled into `CuriousContraptions.Core` through `CoreRuntimeSource` (`CuriousContraptions.Core/RuntimeSources.props:137`, `:143`, `:146`, `:131`, `:142`), the same assembly as `engine/gpu/PhysicsDeclarations.cs` (`:79`); `CuriousContraptions.Simulation` removes those sources and references Core. So compile-side admission can call the engine narrowphase (R1). A worker-side check at `BrowserGpuTransport.Stage` was considered and rejected: a non-`GpuAdmissionException` throw from `_device.Admit` reaches `WorkshopSimulation.Construct`'s last catch and faults the world (`engine/gpu/WorkshopSimulation.cs:176-181`), and it would contradict §3 step 1.
- Main-side path traced: `BrowserWorkshopClient.PrepareCommand` compiles (`engine/gpu/BrowserWorkshopClient.cs:299`); an `ArgumentException` other than `WorkshopConstructionPreparationRefusal` from compile reaches `MachineWorld.ExecuteWorkshop`'s `catch (Exception)` and sets `WorkshopPhase.Faulted` (`engine/MachineWorld.Gpu.cs:217-224`). Hence the narrower capability row and its catch filter.
- Pair filter of the engine, mirrored by R3: `WorkshopPhysicsEngine.AddCandidatePair` (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs:810-828`) and the broadphase's participation skip (`:754`). The engine's hollow contacts drop `DistanceOnly` supports (`WorkshopHollowKernels.cs:47`) while the placement guard `HollowContactQuery.Overlaps` counts them for hollow pairs (`engine/gpu/HollowContactQuery.cs:59-66`); the design names `HollowContactQuery` as the placement guard (Hollow SDF §1), so hollow pairs use it (R4).
- Known narrowphase limit noted for A1: `CollideSphereSphere` returns no contact when centres coincide (`WorkshopCollisionKernels.cs:308`). A1 has a coincident row; its handling is recorded at implementation.
- Capabilities and tests cited in the contract's probe table were each re-read.

## E3 — first implementation and the second-rule correction (implementation owner)

- First cut: `InitialOverlapAdmission` called from the `PhysicsSceneDeclaration` constructor, joint-pair exemption, and `MachineWorld.ReplaceConstruction` converting an `AdmissionRefusedException` to `InvalidConstruction`.
- Discovery run (`dotnet test CuriousContraptions.tests` without compiler logs; raw `.tools/initial-overlap-refusal-evidence/discovery1.log`): 55 failed of 8,277, of which the static-gate and wire-guard failures needed the compiler logs only.
- While writing A2, found the compiler's delivered `ValidateHollowPlacement` (dynamic payload against hollow walls, `WorkshopEditRejection.InitialOverlap`, own-root exemption via `CompiledIdentityMap.IsChild`): the new check was a second rule for the same behaviour. Advisor consulted; corrected before any fixture edit: one rule at admission, the compiler guard deleted, `WorkshopPhysicsCompiler.Compile` mapping `InitialInterpenetration` to `WorkshopEditRejectedException(InitialOverlap, …, cause)`, the editor's phase kept on that refusal (`ExecuteWorkshop` previously faulted on it), `ReplaceConstruction` left as it was. Contract Spec Change Log 1.

## E4 — fixtures and readings settled (implementation owner)

- A temporary diagnostic (pair identities, shapes, poses and gaps written to the session scratchpad; removed before the rounds below) attributed each refusal. Corrections are the contract's Implementation Notes table; D1 and D2 are the deleted or rewritten authored-overlap rows.
- Own-root-only exemption refused `PresentationRouteTests.DisplacedDependentHingeKeepsSignedSlotPoseInReadyPreviewAndInstalledArt` (a hinge supported by another hinge), `PrismaticWorkBudgetTests.MovingSupportReceivesEqualReactionAndSharesTheRelativeMotionWork` and `WorkshopPhysicsLawPrismaticTests.AMovingTiltedPairPreservesReactionMomentumAndBoundedTotalEnergy` (two self-owned bodies of one prismatic, collision disabled). Exemption settled as the union of joint pairs and own-root pairs (R3).
- The planned coincident-centres A1 row was admitted: `CollideSphereSphere` returns no contact at `distSq <= 1e-12`. Not special-cased; deferred-work follow-up 1.
- `WorkbenchCapacityTests`' second field first moved to x 30 with 4 m columns exceeded the ±64 m position domain for the 409/410-bend rows; settled at x 26 with its original 1.6 m columns (static bends only).
- No lesson, puzzle or `content/` construction was refused; no lesson test changed outcome.

## E5 — handoff checks (implementation owner)

- Maintainability gate after the final source change: `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root <root>`: violations 0 (metrics 0, coupling 0), `Coupling dependencies: contract=4676, model=4, intrusive=0; violations=0`, both canary PASS lines. Raw `.tools/initial-overlap-refusal-evidence/maintainability2.log` (first run, before the exemption change, also PASS: `maintainability1.log`).
- Full local round (compiler-proof capture with `CSHARP_STATIC_GATE_BINLOGS` and the deferral filter, exactly the local-test-authority commands; script `full-round.sh` in the session scratchpad; raw `full-round-2.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8275/0/8275. Zero failures, `Skipped: 0`. An earlier full round (`full-round-1.log`) failed 3 tests, the own-root-only refusals of E4.
- Written after the final round started, read by no test: the contract, this run log, `deferred-work.md`, `sprint-status.yaml` and `TODO.md`.
- Hot path: at this point `CollideHollow` called the existing `Partner` mapping it duplicated; E6 restored it to the baseline.

## Close note

- Recurring class: a test authored a dynamic overlap to exercise push-out (D1, D2); now refused at admission.
- Left unresolved, written to `deferred-work.md#initial-overlap-refusal-follow-ups`: the coincident-sphere narrowphase gap, the Hollow SDF §1 wording, and the missing direct case of a dynamic pair pushed apart.
- Capability found late: the compiler's delivered hollow guard (E3), absorbed in-slice as the rule it generalises.

## E6 — pre-handoff amendment of the candidate (implementation owner)

- After the first candidate commit (`12ff8f8e`, through the hook), the advisor's pre-handoff check: `CollideHollow` restored exactly to the baseline (no per-tick code changes, so no cost re-timing applies; `Interpenetrates` still uses the existing `Partner`); the A1 prismatic row flipped to connected collision so it pins R3's own-parent reading rather than the engine's skip; Spec Change Log 1 reworded from the design sentence; A3 cites `LaunchLessonSolveTests.AuthoredLessonSolvesAndOneMissingCausePreventsTheGoal` (every Playable lesson's solution, three cadences; the 19 Planned entries declare no placements).
- Maintainability gate on the amended sources: violations 0 (metrics 0, coupling 0), the same coupling summary, both canaries PASS (`maintainability3.log`).
- Full local round on the amended sources (same commands, raw `full-round-3.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8275/0/8275. Zero failures, `Skipped: 0`. Written after it started, read by no test: the contract and this run log.
- The candidate commit amended through the hook; one commit on `9b8b9183`.

## E7 — coordinator rulings on the three follow-ups (13 December 2026, implementation owner)

- Rulings received after handoff of `68bb259d`: all three follow-ups fixed in this slice, none deferred (contract Spec Change Log 2). Ruling 45: keep `WorkshopEditRejection.InitialOverlap` with the typed cause; Hollow SDF §1 (Scratch & Placement Guard) amended to name it and cite Scene Graph §1's compile-side admission.
- Coincident centres: `CollideSphereSphere` now gives coincident centres world +Y at the full depth r1 + r2. The other solid kernels the rule relies on were checked by A1 rows for coincident starts (box–box, sphere in box, sphere on a cylinder's axis, cylinder–cylinder, box in cylinder): each already reports the overlap and is refused; only the sphere pair needed the change (scoped `InitialOverlapAdmissionTests`, 14/14, raw `scoped4.log`). Runtime row A4 (b) added. No cost re-timing (degenerate branch only, by the ruling).
- Moving-pair recovery: the deleted dynamic-support rows return as A4 (a), the 7 mm oblique pair written into the committed world after admission (`LawWorld.SetLocal`); motion cannot reproduce a known depth because contacts are speculative over the tick's closing distance (`WorkshopPhysicsEngine.cs:1034`). Scoped recovery and admission tests 73/73 (`scoped5.log`).
- First full round on these sources (`full-round-4.log`): one failure, `BallDetectorTests.PassageSensorTracker_MultipleBodies_TwoSeparatedBalls`, two balls authored on one centre, now refused at compile. Corrected by authoring the second ball 1 m behind (the tracker's supplied body states unchanged); `BallDetectorTests` 12/12 (`scoped6.log`). Contract fixture table updated.
- Full local round on the final sources (same commands, raw `full-round-5.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8290/0/8290 (15 new rows: six A1, nine A4). Zero failures, `Skipped: 0`.
- Maintainability gate on the final sources: violations 0 (metrics 0, coupling 0), `Coupling dependencies: contract=4676, model=4, intrusive=0; violations=0`, both canaries PASS (`maintainability4.log`).
- `deferred-work.md`'s follow-ups entry removed (all resolved) and the contract's `deferred` list emptied; the E5 close note's "left unresolved" line is superseded by this entry. `deferred-work.md`, `TODO.md` and Hollow SDF §1 were edited before the final round, which covered them; written after it started, read by no test: the contract and this run log.
- The candidate commit amended through the hook; one commit on `9b8b9183`.

## E8 — the moving-pair overlap by motion (13 December 2026, implementation owner)

- Advisor check of `a43b5ee3` against ruling 3: the overlap must arise by motion, and E7's claim that motion cannot produce one was asserted, not measured. Measured with a temporary probe test (deleted with `git rm` before the round below; raw `probe1.log`, `probe2.log`).
- Heavy box dropped on a 1 kg ball (r 0.1 m) resting on a static floor: box 20, 50, 100 and 1000 kg, drops 0.03 and 0.3 m, 60 and 120 Hz: peak box–ball and ball–floor penetration 0.200 mm (s_slop) in every case. The stacked exact solve holds; no overlap beyond slop.
- Spinning arm (half extents 0.4 × 0.03 × 0.03 m, 1 kg) striking a resting 1 kg ball (r 0.05 m), zero gravity: 30 rad/s at 60 Hz 2.011 mm; 60 rad/s at 60 Hz 2.250 mm; 60 rad/s at 120 Hz 4.312 mm; 120 rad/s at 60 Hz 4.541 mm. Contacts are speculative along the linear closing distance only (`WorkshopPhysicsEngine.cs:1034`), so a turn within a tick overlaps. This corrects E7's "motion cannot reproduce" line: motion reaches an overlap, but not a chosen depth.
- The strike became A4 (a), `ABallStruckDeepByASpinningArmIsPushedOutWithoutMovingTheirCentreOfMass` (60 rad/s, three cadences; peak over 1.5 mm asserted, centre of mass within 0.1 mm every tick, ends within 0.5 mm); the committed-depth case is A4 (c) for the cap per tick. A1 gained the off-centre sphere-on-axis row; the Hollow SDF §1 link gained its anchor. Scoped `InitialOverlapAdmissionTests` and `WorkshopPhysicsLawRecoveryTests` 77/77 (`scoped8.log`). Contract Spec Change Log 3.
- Full local round on the final sources (same commands, raw `full-round-6.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8294/0/8294. Zero failures, `Skipped: 0`.
- Maintainability gate on the final sources: violations 0 (metrics 0, coupling 0), `Coupling dependencies: contract=4676, model=4, intrusive=0; violations=0`, both canaries PASS (`maintainability5.log`).
- Written after the final round started, read by no test: the contract and this run log. The candidate commit amended through the hook; one commit on `9b8b9183`.

## E9 — review pass 1 repair (14 December 2026, implementation owner)

- The coordinator's review pass 1 findings on `91ce0bc4` were recorded as one row each in the contract's Review Triage Log. Item 0 (`ValidatePreparedGasPlacement`, Forward-Only) is pending the coordinator's answer and was not touched. Items 1–6 were patched and item 7 recorded (contract Spec Change Log 4).
- Ruling 46: the admission exemption is now exactly the pairs the engine never collides plus a child against its own root joined to it by a declared revolute or prismatic. A1 grew from 15 to 23 rows: six joint and owner rows, and four dynamic hollow rows. The full round below refused no delivered package, lesson or content under the narrowed exemption, so nothing was widened.
- The spinning-arm test was deleted. E8's probe measurement (2.0 to 4.5 mm by motion) stays here as the evidence that a committed overlap is a reachable start for the `LawWorld.Place` recovery tests. D1's three penetrated hollow rows, the tilted-cylinder 1 mm start and D2's dynamic-support cadence rows were restored that way. The coincident sphere normal is oriented so a dynamic partner of a static sphere rises out of it, and a new runtime row covers it. The recovery tolerances follow 24ag.
- Smaller fixes:
  - the refusal names its colliders;
  - the header returns to Build Mode;
  - the typed cause is asserted;
  - `ICoreGeometry.IsHollow` was deleted;
  - `BallDetectorTests` now supplies ball B at its authored -2.0 m. Step 1 moves it to -1.0 m, because -0.4 m exceeded the fixture's 64 m/s speed domain (scoped `BallDetectorTests` 12/12);
  - A3 was corrected.
- Scoped tests (admission, recovery, the restored hollow rows, the hollow refusal, A2, `BallDetectorTests`): 109 run, 108 passed. The one failure was the ball B speed domain fixed above (raw `scoped9.log`).
- First full round on these sources (`full-round-7.log`): all green, CuriousContraptions.tests 0/8307/0/8307. The advisor's pre-amend check found the following, each settled before the final round below:
  - The new static-sphere row exercises the oriented branch. `AddCandidatePair` keeps collider-index order (`WorkshopPhysicsEngine.cs:812`), and neither the declaration constructor nor `CompiledMemoryLayout` reorders colliders. So the static sphere declared first is `colA`, and the old +Y normal would end the ball 0.1 m below. `RigidMotionKind` is `{ Static, Dynamic }`, so `== Static` is "not dynamic".
  - That row's upper bound became the 0.5 mm s_slop band, which excludes a launch, in place of +1 µm (scoped recovery tests 64/64, `scoped10.log`).
  - A3's Planned-lessons sentence now cites its evidence.
- Full local round on the final sources (same commands, raw `full-round-8.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8307/0/8307. Zero failures, `Skipped: 0`. The +13 against E8: eight A1 rows, three D1 rows, two D2 rows and three static-sphere rows added, three strike rows deleted.
- Maintainability gate: violations 0 (metrics 0, coupling 0), `Coupling dependencies: contract=4676, model=4, intrusive=0; violations=0`, both canaries PASS (`maintainability6.log`). The change after it touched only a test project, which the gate excludes. `git diff --check 9b8b9183` clean.
- Written after the final round started, read by no test: the contract and this run log. The candidate commit amended through the hook (`841bd893`); one commit on `9b8b9183`.

## E10 — owner decision 24ak and the deviation rulings (14 December 2026, implementation owner)

- Item 0 was decided by the owner as decision 24ak, recorded beside 24aj in `docs/planning/elements/readiness/owner-decisions-2026-11-22.md`. `ValidatePreparedGasPlacement`, its call in `Compile` and its file (`WorkshopPhysicsCompiler.GasPlacement.cs` with its `.uid`) are deleted (validated deletes, `git rm`). `WorkshopEditRejection.InitialOverlap`'s summary names its one producer, the admission rule. Triage row 0 is patched.
- Before writing the new Balloon test, a temporary probe (raw `probe3.log`; deleted with `git rm` before the round below) read the scene. The Vacuum envelope's radius is 0.907 m, so at x 0 it starts 7 mm into the wall's face at x 0.9. It is pushed clear within the first 0.17 s, to x −0.0068 (0.2 mm gap), with no sideways speed. It ruptures only later, on landing on the bench at 6.6 m/s in vacuum, which is unrelated to the wall. So `BalloonTests.AVacuumEnvelopePreparedIntoAWallIsAdmittedAndPushedClearWithoutBeingFlung` asserts the first 0.25 s; its bounds come from the predicted defects (contract A5), not from the probe.
- No design text named a gas-envelope placement refusal. Two planning rows did, and now state the outcome and cite 24ak: CAT-003 row 8 and EL-125 row 6.
- Rulings applied:
  - The player's refusal text drops the raw ids; `AdmissionRefusedException.Detail` keeps them for diagnostics. Mapping bodies back to part instances would need structured ids on the shared refusal type, which is not cheap, so the editor text names no part. A2 asserts the exact text again.
  - The BallDetector step change and the static-sphere 0.5 mm bound are accepted unchanged.
- Scoped `BalloonTests`, A2, A1 and the hollow refusal: 41/41 (`scoped11.log`).
- Full local round on the final sources (same commands, raw `full-round-9.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8307/0/8307. Zero failures, `Skipped: 0`. The count is unchanged because the Balloon test is rewritten, not added.
- Maintainability gate: violations 0 (metrics 0, coupling 0), `Coupling dependencies: contract=4674, model=4, intrusive=0; violations=0` (two fewer dependencies with the deleted check), both canaries PASS (`maintainability7.log`). `git diff --check 9b8b9183` clean.
- Written after the final round started, read by no test: the contract and this run log. The candidate commit amended through the hook; one commit on `9b8b9183`.

## E11 — review pass 2 repair (14 December 2026, implementation owner)

- Items 1–7 of the coordinator's pass-2 findings on `3c5d0ff6` are repaired. Contract Review Triage Log pass 2 has one row per item; Spec Change Log 6 records rulings 46a and 47.
- Ruling 46a: `InitialOverlapAdmission` exempts a collision-enabled joint pair when `owners[a] == owners[b]`. The enum doc, the class and test summaries, R3 and Hollow SDF §1 now say this one way. A1 gains two rows: siblings joined to each other (admitted) and a child joined only to a sibling, lying in its root (refused).
- Ruling 47: `PlacementPose`'s grid-pose hollow branch is deleted. `ICoreGeometry.HollowOverlaps` stays because the lifted pose's `Overlaps` still calls it. Deleted after grep, having no production caller: `ICoreGeometry.MaterialSupport`, `ICoreGeometry.CreateMaterialQueryWorkspace`, `IMaterialQueryWorkspace` (whose one production use was that factory), and `CompiledIdentityMap.IsChild` with its owner map.
- Probe:
  - The first scoped run (`scoped12.log`, 239/245) failed the new penetrated-hollow check as the brief worded it, `|(vA − vB)·d| ≤ 0.075`. Two other failures were test-side: the ball has more than one collider, so `Single` failed in two places, and an ambiguous `ColliderShapeKind` broke the build.
  - A temporary `ProbeHollowPairTests.cs` printed the first 12 ticks of Tube/Frustum and Frustum/Frustum, penetrated and clear. It was validated before creation, and removed with `git add` + `git rm -f` before the round.
  - Result: after contact the clear pair's centres close at 0.115 m/s (Tube/Frustum) and 0.108 m/s (Frustum/Frustum), and the penetrated pair's at 0.099 and 0.123 m/s. The rims meet off-centre and the shapes turn, so the centres keep closing while the contact point does not. The 0.2 mm start, which equals s_slop, behaves as the clear start does, so there is no gameplay defect.
  - The test contract was corrected, not widened. The penetrated pair's signed opening speed must be at most the same pair's clear-start opening plus 0.075 m/s, half the v_push that a committed push would add.
- Tolerances: every rounding-scale bound this slice added, restored or rewrote now names its defect, the predicted value and the correct value (contract D1, D2, A4). The 0.5 mm band is named the seat band; s_slop is 0.2 mm.
- Process note: three writes went to disk before their written content was validated:
  - the `HollowElementTests` detail assertion;
  - the probe file, whose validated content differed by one line;
  - the `PlacementPoseTests` refusal assertion. The written form was fully qualified and on two lines, but the validated diff used the short single-line form, and a search-equals-replace call does not count as validation.
  The two test files were then validated as written, using their exact `git diff HEAD` hunks, and both returned `allow`. The probe's written line was validated straight after its write, also `allow`. The content was not changed.
- Ruling 47's premise was checked: the deleted branch sits after `Rest`'s dynamic-only return (`engine/PlacementPose.cs:124`), so no static candidate reached it.
- Scoped run over every touched test class, after fixes: 245/245 (`scoped14.log`).
- Full local round on the final sources (raw `full-round-10.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/332/0/332; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/8312/0/8312. Zero failures, `Skipped: 0`. The total rises by 5: two A1 rows and three ball-first static-sphere rows.
- Maintainability gate: violations 0 (metrics 0, coupling 0), `Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0`, both canaries PASS (`maintainability8.log`). `git diff --check 9b8b9183` clean.
- Written after the final round started, read by no test: the contract's verification line and this entry. The candidate commit is amended through the hook; one commit on `9b8b9183`.

## E12 — review pass 3 repair, blocked on item 2 (14 December 2026, implementation owner)

- Items 1, 3, 4, 5 and 6 are repaired in the working tree, and item 7 is recorded (contract triage pass 3). Item 2 is blocked and its ruling is requested. The candidate is **not amended**: `HEAD` stays `f8aba3b9`, and no full round or gate has run on this tree.
- Probe:
  - A temporary `ProbeHollowPairTests.cs` was validated, created, and removed with `git add` + `git rm -f`. Raw logs: `.tools/initial-overlap-refusal-evidence/probe-pass3.log`, `probe-pass3b.log`, `probe-pass3c.log`.
  - Each run placed A at 2 m less the depth along the approach line after admission at 2.02 m, then stepped 60 ticks at 120 Hz.
  - The clear start contacts at tick 5, after which the centres close at −0.100 to −0.117 m/s with kinetic energy 0.075 to 0.076 J.
  - Contact by start depth:

    | Pair | 1–5 mm | 8 mm | 12 mm | 20 mm |
    | --- | --- | --- | --- | --- |
    | Tube/Frustum | contact | none | none | none |
    | Frustum/Frustum | contact (5 mm) | not run | none | none |
    | Frustum/Tube | not run | not run | not run | none |
    | Tube/Tube | not run | not run | contact | not run |

  - "None" means no contact at all: the opening speed holds at −0.500 m/s, kinetic energy at 0.125 J, and the gap shrinks 4.17 mm per tick for all 60 ticks, so A passes through B.
  - Admission refuses every one of those poses when authored, 8, 12 and 20 mm included (`probe-pass3c.log`).
- Cause: admission's `HollowContactQuery.Overlaps` counts the `DistanceOnly` witness that `Measure` returns, while the narrowphase's `CollideHollow` skips `DistanceOnly` (`CuriousContraptions.Simulation/WorkshopHollowKernels.cs:64`). Past about 8 mm a frustum pair has no supported candidate left, so the solver gets no contact.
  - This is outside the 5 mm Temporary Penetration envelope.
  - Recovery reaches the cap only at 8.5 mm (s_slop + v_push·h/β = 0.2 mm + 8.3 mm). So the requested cap-reaching penetrated rows cannot be built for these pairs without engaging this narrowphase limit.
- Item 2 done meanwhile:
  - the clear-run end-value comparison is deleted;
  - the energy allowance is 0.0156 J, half the 0.031 J of an exchange applied to one body only;
  - the momentum bound stays.
  - The penetrated rows keep their 0.2 mm start pending the ruling.
- Scoped run over every touched test class plus admission and declaration tests: 614/614, `Skipped: 0` (`.tools/initial-overlap-refusal-evidence/scoped15.log`). Build: 0 errors, 0 warnings (`build-pass3.log`).
- `maintainability8.log` is copied into the evidence directory. `full-round-10.log` (107 KB, mostly build output) stays at its scratchpad path: a copy would have to pass through Read and Write, since cp is not allowed. The next round writes its logs to the evidence directory.

## E13 — owner decision 24al, two kernel attempts, blocked (14 December 2026, implementation owner)

- 24al is recorded in `owner-decisions-2026-11-22.md` beside 24ak. The candidate is **not amended**: `HEAD` stays `f8aba3b9`. No full round or gate has run on this tree. Raw logs are in `.tools/initial-overlap-refusal-evidence/` (`probe-pass4*.log`, `scoped16.log`, `scoped17.log`, `cost-pass4.log`, `build-pass4*.log`); the throwaway probe `ZzHollowDepthProbe.cs` was validated, created, and removed with `git add` + `git rm -f`.
- **Cost baseline** (before any kernel edit, Debug, this machine, SDK 10.0.403): 16 dynamic tubes and frustums standing in contact on the bench with a ring on each, 240 ticks, one warm-up then five runs: 177.41, 177.72, 177.45, 178.16, 178.04 ms per tick, median 177.72. No "after" timing: the kernel is not final.
- **Candidates at depth** (`probe-pass4-candidates.log`): past 8 mm, Tube/Frustum, Frustum/Frustum and Frustum/Tube return only `DistanceOnly` witnesses, whose normals point along the approach (n·d 0.98 to 1.0). At touching depth, witnesses on coincident caps and on side-by-side ends carry sideways or vertical normals at gap 0, beside the supporting pairs' normals.
- **Hollow against solid:** the skip never applied there. `DistanceOnly` is produced only in `SurfaceWitnesses`, and only `CollideHollowPair` reaches it (two hollow solids).
- **Attempt 1** (in the working tree, uncommitted):
  - `CollideHollow` no longer skips witnesses.
  - `HollowContactQuery.Overlaps` counts every candidate beyond the slop.
  - `DistanceOnly` is renamed `Witness`.
  - Results:
    - Every hollow-touching test class (1380 tests, `scoped16.log`) passed with the old rows.
    - Stacked tube, frustum and ring slide unchanged on a tube at friction 0 and 0.3. The frustum picked up 0.8 mm/s vertical speed and 1.6 mrad/s spin and still slid freely (`probe-pass4-slide.log`).
    - With the rewritten rows (20 mm start, per-tick opening bound, the new deep Frustum/Frustum row), 1490 of 1494 pass (`scoped17.log`). The three penetrated rows and the new row fail the opening bound, at 5.1 mm (TF and FT, tick 13) and 8.0 mm (FF, tick 7) in one tick.
  - The trace (`probe-pass4-trace.log`, `probe-pass4-trace2.log`; brute is a volumetric sample of the deepest point inside both solids, onA and onB a dense sample of each surface inside the other):
    - Contact fires on tick 1, so A no longer passes through at 0.5 m/s, and recovery opens about 0.9 to 1.05 mm per tick.
    - Then the measure drops its deepest witness. Frustum/Frustum goes from 8.7 to 0.7 mm between ticks 6 and 7 while the centres move 0.3 mm and onA and onB stay at 8.3 mm.
    - After that the overlap stalls: about 8 mm for two frustums (outside the 5 mm Temporary Penetration envelope) and 3 to 4 mm for a tube against a frustum, with the centres closing at 0.095 m/s.
    - The clear rows never overlap (brute 0 throughout); their centres close after contact because A tilts past B's rim. Tube/Tube from 20 mm separates cleanly.
  - Cause (`SurfaceWitnesses` instrumented temporarily, then reverted):
    - The grid's local minimum on the wall moves from v = 1/32 to the rim (v = 0) once A dips below B's end face.
    - The coordinate descent then refines u first along the rim. It slides to u 0.5166, where the rim is shallowly inside B, and v refinement there stays at the rim.
    - The deep point at u 0.5, v 0.008 is never reached.
- **Attempt 2**, reverted: refining v before u found the deep point (TF then tracks the dense sample within 0.5 mm and recovers smoothly). But for two frustums at tick 8 the manifold held a vertical witness normal (n·y 1.0) against a sloped supporting normal, and A jumped 105 mm in one tick with no change of velocity.
- No third attempt was made. What remains is a measure-and-normal design question beyond Hollow SDF §3, which the coordinator's brief routes to a report with options:
  1. Make the witness search complete at rim kinks: run both descent orders, or add each rim circle's deepest point as a witness, as the box and cylinder pairs do. Either costs refinement work.
  2. Give a hollow pair's contacts one consistent separation normal at depth, so kink normals cannot oppose each other.
  3. Both, as their own engine slice, with this slice keeping attempt 1 and its rows reduced to what attempt 1 delivers (contact at every depth the measure finds, no pass-through at the start speed); the owner would accept the stall as a known defect.
- Test observable: `MeasuredGap` reads the production measure, so it is circular. An independent oracle is needed (exact surface points from each meridian measured by the other's `HollowSolid.Distance`, error at most 0.3 mm). The rows' start-depth check at `tick == 0` never runs, because `Step`'s callback starts at tick 1.
- The §3 sentence and Spec Change Log 7 drafted for this pass are withdrawn until the ruling; contract triage pass 3 row 2 reads blocked.

## E14 — the coordinator's ruling on E13: checks 1 and 2, attempt 3 (14 December 2026, implementation owner)

- **Protecting the work:** two local WIP commits on `f8aba3b9`, made through the hook: `a0e1fc9a` (pass-3 repairs and test rewrites) and `e2554587` (kernel attempt 1). They are squashed into the candidate below. No stash was used.
- **Correction to E13:** scoped17's opening-bound failures came from the circular `MeasuredGap`. The independent oracle `SurfaceGap` (below) shows attempt 1 opening at most 1.06 mm per tick (TF) and 0.92 mm (FF), under the 1.875 mm bound. Attempt 1's real defect is a stall. Velocities froze and recovery crept at about 0.03 mm per tick: FF at about 8.2 mm from tick 7 (over the 5 mm envelope), TF at about 4.3 mm from tick 14 (`probe-a3-attempt1.log`).
- **Check 1, the witness normal** (`probe-a3-attempt1.log`): it was not a placeholder. It was the target's nearest-feature normal, with a consistent sign in both measuring directions. But every deep witness sits on the target's medial tie between wall and end. There the central-difference gradient has magnitude 0.634 (the frustum's 101.3° corner) or 0.707 (the tube's 90° corner), and the written normal was one of the two one-sided normals. The coplanar-end witnesses at gap 0 carried a normal opposite to the gradient (dot −1).
- **Check 2, attempt 1 against the base kernel** (`probe-a3-base.log`), on the 3.74 mm Tube/Frustum start:
  - The base kernel stalls near 2.4 mm. At tick 40 it is still at −1.30 mm (FT) and −0.54 mm (TF).
  - Attempt 1 reaches −0.24 mm (FT) and is clear by tick 33 (TF). So attempt 1 is no regression.
  - At 20 mm the base kernel passes through: FF closes 2.9 mm per tick to −73 mm by tick 20.
- **Step-3 prescriptions measured offline before the kernel changed** (`probe-a3-attempt1-rims.log`, `probe-a3-search.log`):
  - Rim circles cannot reach the deep point. At every stalled pose the 4096-sample rim minima lie within 0.14 mm while the oracle reads 4 to 8 mm. The deep point is on the wall just above the coplanar ends, in a lens shorter than one grid row.
  - Running both descent orders and keeping the deeper reaches the oracle within 0.01 mm at every logged pose. The u-first order alone misses by up to 8 mm.
  - A central-difference normal is the wall/end bisector at a crease, about 50° into the ends. It was not built.
- **Attempt 3** (one rule at every depth):
  - `SurfaceWitnesses` refines each grid minimum in both orders (`Descend`) and keeps the deeper.
  - `WitnessNormal` takes the direction in the target's incident cone best aligned with the source's reversed cone, with ties going to the nearest feature's normal. Features within the 0.2 mm contact allowance are incident. A witness whose best alignment is not positive is no contact.
  - A first variant required exact membership in both cones. It dropped every grazing witness at a 0.2 mm overlap, because descent leaves a grazing witness at u 0.5217285 against the symmetric 0.5218042 (`probe-a3-graze3.log`). That variant was not kept.
  - The kept rule (`probe-a3-rule.log`, `probe-a3-caps.log`):
    - At deep ties it equals the cone direction (dot 1.0).
    - It keeps grazing witnesses within about 5e-4 rad of the wall normal.
    - It rejects the coplanar-end witnesses (score −1).
  - Hollow SDF §3 gains "Hollow–Hollow Surface Witnesses", which states the rule; this is flagged to the coordinator.
- **Recovery with attempt 3** (`probe-a3-k3.log`, oracle): the 20 mm FF start reaches −0.27 mm and TF −1.77 mm by tick 20, opening at most 1.07 mm per tick, with no stall. The 3.74 mm starts are clear by tick 30.
- **Tests:**
  - `MeasuredGap` is deleted. `SurfaceGap` subdivides each face's parameter cells, prunes by the 1-Lipschitz bound, and measures with the other solid's `HollowSolid.Distance` to within 0.15 mm.
  - The start-depth check runs on the first observed tick.
  - The 20 mm rows and the per-tick opening bound are kept.
  - New `StackedAndSideBySideHollowPartsStayAtRest`: a ring on a tube, plus a tube and a frustum standing against it, for 5 s. Drift and turn between 1 s and 5 s are bounded at half of attempt 1's 0.8 mm/s and 1.6 mrad/s creep.
  - Hollow scoped run: 398/398, `Skipped: 0` (`scoped19.log`).
- **Cost** (`cost-pass4.log`): measured on E13's scene with the same method. Each value is the median of five runs, in ms per tick.

  | Variant | Median | Against the 177.72 baseline |
  | --- | --- | --- |
  | Both orders at four passes each | 277.73 | +56 % |
  | Diagnostic: the second order removed | 171.49 | Isolates the cost in the doubled refinement |
  | Kept: both orders at two passes each | 171.47 | −3.5 %, inside the 10 % cap |

  - The kept variant splits the four passes of the old single descent between the two orders, so the refinement work is unchanged.
  - Its scoped run is 399/399 with `Skipped: 0` (`scoped20.log`, which includes the probe).
  - Its oracle trajectories match the four-pass ones (`probe-a3-k4.log`).
- The throwaway probe `ZzHollowDepthProbe.cs` was validated, created and removed (`git add` then `git rm -f`).
- **Full round 11** (`full-round-11.log`): 0 failed and `Skipped: 0` in every project: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8315. Builds had 0 warnings and 0 errors.
- **Maintainability** (`maintainability9.log`): FAIL. `SurfaceWitnesses` had cyclomatic complexity 26, over the limit of 25, after the second descent order was added. The both-orders refinement moved into `DeepestDescent`. Behaviour is unchanged, including the tie going to the u-first order. The rerun (`maintainability10.log`) is PASS with 0 violations (metrics 0, coupling 0) and both canaries. The cost table above was timed before this behaviour-neutral extraction and was not re-timed.
- **Full round 12** on the final sources (`full-round-12.log`): WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8315/0/8315 (failed/passed/skipped/total). Builds had 0 warnings and 0 errors.
- **A3 scope:** admission now counts every hollow witness beyond the slop. The round shows that no Playable lesson's solution and no tested fixture is newly refused. No test compiles a Planned lesson's solution, so a Planned lesson with hollow parts is not covered by this check.
- `git diff --check 9b8b9183`: clean after the final edits.

## E15 — review pass 4 repair (14 December 2026, implementation owner)

Candidate under repair: `0fc01dcc`. The repairs are on a hook-made WIP commit `e612d5b9` and then the working tree, and are squashed into one candidate on `9b8b9183`. Raw evidence is in `.tools/initial-overlap-refusal-evidence/` (gitignored).

- **A, one witness search, two readings.**
  - `CandidateBuffer.DeepestWitness` keeps the smallest gap of every hollow-pair surface witness, whatever its normal. `Overlaps` (admission and the placement composer) refuses when that gap or any candidate's gap is beyond the slop. `Measure` (the runtime's narrowphase) emits only the witnesses whose cone-aligned normal is positive.
  - The search itself is unchanged: grid, descents and passes are the same, plus one float minimum per witness. So the cost was not re-timed against the 177.72 ms cap.
  - Hollow SDF §3 now states the split. Spec Change Log 8 records it.
  - A1 gains five rows: coaxial identical tubes telescoped 0.2 and 0.4 m (refused), identical tubes 1 mm apart side by side (refused), a thin coaxial sleeve inside the tube's wall (refused), and the same tubes 2.0001 m apart (admitted). The existing rows have no body-order variants, so none were added.
- **F2, `IdenticalHollowSolidsDoNotInventOpposingSurfaceNormals`.** The solids are offset 1 mm along x (`probe-pass5-identical.log`):
  - Tube and Torus: 0 runtime rows. `Overlaps` is true at a 0.5 mm slop and false at 1.5 mm.
  - Frustum: one row at 1 mm offset (two at 0.5 mm, five at 2 mm). Each is a Witness at gap −0.0001 mm with n = (0, ±1, 0), at the bore rim lying on the other frustum's top end. This is real axial geometry at gap 0, not a sideways push.
  - So the test brackets the depth between the two slops, and bounds every runtime contact to \|n·x\| ≤ 0.5 and no deeper than 0.2 mm. The defect it excludes is a radial normal (\|n·x\| about 1) at 1 mm deep. The earlier `count == 0` would have failed on the frustum's real rim contact.
- **B, measured; no kernel change.** Two coaxial dynamic hollow parts end on end, the upper pressed in after admission (`LawWorld.Place`), friction 0, 60 ticks (`probe-pass5-thinwall.log`). Rows are the runtime contacts at the start. t1 and t60 show the axial overlap and lateral offset. A negative overlap is a gap.

  | Upper on Tube, wall | Pressed | Rows (axial/radial) | t1 overlap, lateral | t60 overlap, lateral |
  | --- | --- | --- | --- | --- |
  | Tube, 3.906 mm | 1 mm | 16 (16/0) | −29.7 mm, 281 mm (both tilted 255 mrad) | +65.6 mm, 391 mm |
  | Tube, 3.906 mm | 2.5 mm | 4 (4/0) | 1.69 mm, 0.57 mm (tilt 27 mrad) | +32.2 mm, 154 mm |
  | Tube, 3.906 mm | 4 mm | **0** | 3.59 mm, 0.26 mm | −88.1 mm (thrown apart), 2.2 mm |
  | Tube, 3.906 mm | 5 mm | **0** | 0.45 mm, 0.49 mm | −11.0 mm, 2.1 mm |
  | Frustum, 3.906 mm | 1 / 2.5 / 4 / 5 mm | 22 (19/3) / 14 (6/8) / 7 (0/7) / 8 (0/8) | — | 0.206 / 0.205 / 0.206 / 0.205 mm, lateral 0.3–2.3 mm |
  | Tube or Frustum, 300 mm | 1 to 5 mm | 8 to 19 | — | 0.206 mm, lateral 0 |

  - Contact does not hold at every depth to 5 mm. Thin Tube on Tube has no contact once pressed more than one wall (3.9 mm), because each wall then lies past the other's medial crease. Thin Frustum on Tube keeps only radial witness rows at 4 and 5 mm (gap −1.915 mm), yet still recovers.
  - Per the ruling, this pass stops after A and C, with no attempt 4.
  - **Thin-wall Tube/Tube fling (current tree, placed starts). First escalation item beside the contact-lost rows.** At 1 mm each tube moves about 130 mm sideways and tilts 255 mrad within one tick, while v and w read 0. That is about 100 times the 1.25 mm per tick recovery cap (v_push·T), so it is not recovery: some uncapped position path moves the bodies. At 2.5 mm the tilt is 27 mrad in the first tick, and both cases end nested.
    - The drop test below, the reachable case, does not show it.
    - It is not attributed. `LawWorld.Place` does not exist at `9b8b9183`, so the parent was probed from authored overlapped starts instead (`probe-pass5-base-thinwall.log`). Those recover to about 0.20 mm with lateral 3.4 mm and no tilt, and stall at 2.43 mm (Tube/Tube, 2.5 mm) and 2.95 mm (Frustum/Tube, 4 mm).
    - No code change was made.
  - **Drop comparison** (`probe-pass5-drop.log`, `probe-pass5-base-drop.log`). This is the reachable case. The upper part is authored 0.5 mm clear, falling at 0.5 m/s under gravity, onto a static or dynamic tube, for 60 ticks; the same probe ran in both trees.
    - At `9b8b9183`, every thin-wall pair falls straight through: overlap 1059 to 1206 mm at tick 60, still falling at 4.5 to 5.1 m/s.
    - On this candidate every thin-wall pair is caught. It ends at 0.201 to 0.206 mm, with the maximum overlap 0.46 mm and tilt at most 0.19 mrad. Lateral drift is 1.7 to 2.7 mm, except Tube on static Tube at 12.6 mm (friction 0).
    - Thick walls hold in both trees.
- **C1.** `AddHollowCandidate` merges by point alone. The hollow scoped run passes.
- **C2.** `ADeepFrustumPairSeparatesInsteadOfPassingThrough` is deleted. The momentum theory's penetrated rows end within 10 mm. The defect reaches 72.8 mm (FF) and 86.1 mm (TF) by tick 20, still deepening 2.9 and 3.5 mm per tick (`probe-a3-base.log`). The correct case ends under 2 mm.
  - The 10 mm bound would not catch E13's attempt-1 stall at 8.2 mm. The per-tick opening bound and the start-depth check are unchanged.
- **C3, `AFrustumSlidesLevelAndARingRestsOnATubeEnd`** (`probe-pass5-slide.log`, current kernel).
  - **Frustum slide on a static tube end, friction 0, 0.5 m/s.**
    - Height holds about 0.1 mm into the end, with no rise.
    - The landing transient peaks at 0.806 mrad/s between ticks 10 and 20.
    - From tick 21 to 60 (x ≤ 0.25 m): \|w\| ≤ 2.5e-4 mrad/s and vy about 1e-4 mm/s.
    - At friction 0.3 the frustum stops at x 0.042 m, which is the control's contrast.
  - **Attempt 1 defect.** `probe-pass4-slide.log` read tick 60 only, from a slightly different start (y 4.9998): vy 0.8 mm/s, w (1.575, ~0, 0.148) mrad/s. The test's exact scene was then run on attempt 1's commit `e2554587` in a scratch worktree (`probe-pass5-att1-slide.log`; a historical commit, not a mutant). It fails the test: settled sliding with kicks to 0.55 mrad/s at tick 35, then 1.46 mrad/s and 0.86 mm/s at tick 48, and 1.37 mrad/s and 0.90 mm/s at tick 54. The bounds are therefore 0.7 mrad/s and 0.4 mm/s, under half of 1.46 and 0.90 (the earlier 0.79 mrad/s was more than half of this scene's 1.46). The probe was validated, created and deleted (`git add`, `git rm -f`), and the worktree removed.
  - **Deviation** (the brief asked for excursion from tick 1):
    - Attempt 1's defect in this scene is a rate kick, not a drift, so the slide reads rates over ticks 21–60.
    - The correct landing transient (0.806 mrad/s) is above the spin bound. The window excludes it.
    - A later support change at x ≈ 0.5 m (ticks 110–120: vy 1.34 mm/s, w 3.6 mrad/s) lies outside the 60 ticks.
  - **Ring on a tube end** (bench, friction 0.3, 5 s): the ring's height above the tube is tracked from tick 1. Correct: 749.8 mm against the authored 750.0 mm, steady, no tilt. The bound is 5 mm; a lost contact falls 49 mm in 0.1 s.
- **C4.** The energy bound is deleted. The test is renamed `TwoMovingHollowPartnersExchangeMomentum`.
- **C5.** The depth oracles read every candidate: `HollowBoundsTests.CheckPair`, `HollowPairsMeasureOffGridGrazingAndSeparatedSurfaces`, `CoincidentOpposedCapsAndRimsRetainDistinctSupportingWitnesses` and the F2 row.
- **C6.**
  - The spec's D1 notes, probe rows, Code Map and acceptance table follow the code.
  - `audit-visible-solid-B2.md` and `spec-engine-multi-collider-dynamic.md` still cite the old test name. They are point-in-time records with line numbers, so they are left unchanged.
- **C7.** `HollowContactSupport`'s doc states the cone rule.
- **C8.** `AdmissionRefusedException.Detail` and its overload are deleted. Admission throws the typed reason only, and the player text is unchanged.
- **D.** Edge Case #1–#3's guards and #6 are rejected. The reasons are in the triage log.
- **E, coincident hollow placement.** The answer and its code citations are in the triage log, row E.
  - The composer cannot reach two coincident moving hollow-only solids. Every hollow-only catalogue part is Static, and two static parts are never measured or collided. So neither the rest path nor admission refuses two coincident static pipes.
  - The composer's first branch, `TubeMouthSnap.Find` (`engine/PlacementPose.cs:102`), joins a coincident pipe end to end only when its other mouth lies within the 0.45 m capture of the target's opposite mouth. A coincident mouth faces the same way, 180° outside the 20° capture.
  - A dynamic candidate is never rested on a dynamic part (`engine/PlacementPose.cs:124`, `:170`).
  - The three dynamic parts with tori (ball, baseball, weight) carry a coincident solid, which A1's coincident rows refuse. (Corrected in E18: the weight's tori are not at a solid's pose, and the linear pusher's slider head also carries a torus; each lies partly inside a solid of its own body.)
- **Probes.** The throwaway `ZzPass5Probe.cs` was validated, created and removed (`git add` then `git rm -f`). The parent-commit scratch worktree was removed with `git worktree remove`.
- **Scoped runs.**
  - `scoped21.log`: 393/394. The F2 frustum row failed on `count == 0`, and the frustum's rim contact above was the reason.
  - `scoped22.log`: 394/394, `Skipped: 0` (Hollow, InitialOverlapAdmission, PlacementPose, WorkshopPhysicsLawRecovery).
- **Conflicts with owner decision 24al's wording, for the coordinator.**
  - 24al says "the runtime narrowphase and admission agree on what is in contact". After A, admission also reads the depth of co-oriented witnesses that the runtime does not solve, as this pass ruled.
  - 24al also says a moving hollow pair "keeps a contact at every depth a Run can reach". Item B shows thin coaxial tubes losing it beyond one wall.
  - The owner decision is left unchanged.
- **Maintainability** (`maintainability11.log`): PASS, 0 violations (metrics 0, coupling 0).
- **Full round 13** (`full-round-13.log`), before the slide bounds were re-based on attempt 1's run: WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8319/0/8319 (failed/passed/skipped/total; +5 admission rows, −1 deleted deep-frustum test). Builds had 0 warnings and 0 errors.
- **Full round 14** on the final sources (`full-round-14.log`), after the slide bounds were re-based: WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8319/0/8319. Builds had 0 warnings and 0 errors. The hollow law class alone passed 209/209 first (`scoped23.log`).
- `git diff --check 9b8b9183`: clean.

## E16 — owner decision 24am, attempt 4 under coordinator ruling 48 (14 December 2026, implementation owner)

Raw logs are in `.tools/initial-overlap-refusal-evidence/`: `probe-r48-*.log`, `rows-at-ac57412d-2.log`, `rows-r48n.log`, `cost-r48.log`, `scoped24.log`, `scoped25.log`. A throwaway probe (`ZzR48Probe.cs`) and its solver hooks were removed before the candidate. The parent-commit scratch worktree was removed with `git worktree remove` after a validated delete of its scratch files.

- **Item 1, the Push-pass fling: a design gap (ruling 48).** In admitted scene 1 (a thin tube dropped coaxially at 4.4 m/s onto a static one) a converged Push face returned the body 8.448 m/s faster than it entered. Two of its Soft rows are nearly antiparallel (179.8° apart). The energy certificate holds on that face, so no existing stop caught it. `hollow-coaxial-push-rise.view`, solved from the committed file on `ac57412d`, gives the same 8.448 m/s rise.
  - **The criterion, the rise bound.** For each body b: √(vᵀM_b v / m_b) ≤ √(v*ᵀM_b v* / m_b) + G. G = Σ s_r(|t_r − J_r v*| + slack tolerance) over the rows with a nonzero committed multiplier. s_r = max(1, max_b 1/√(m_b K_rb)), K_rb being the row's mobility on body b alone. It is derived from the push-cap law and the row targets: one row moves a body by at most its gap, and rows in series from a support add their gaps. It applies to Push only.
  - **Margins** (the largest rise/G over every Push solve, measured on `ac57412d` before the bound):

    | Scene | Max rise/G | Side |
    | --- | --- | --- |
    | Fair moving scene (175,194 converged solves) | 0.520 | no trip, 1.9× margin |
    | R2 to tick 500 (94,227 converged solves) | 0.241 | no trip, 4.1× margin |
    | Columns of 16 and 24 boxes under 16 and 64 kg (top-body Push speeds to 4.42 m/s), load-ratio cubes, knob, hinged wedges 1° and 5°, static wedges 2° to 0.02° | 0 to 3·10⁻⁵ | no trip |
    | Series chain of unit bodies, each contact at v_push from rest | 1 (last body at N·v_push) | no trip; the bound's equality case, kept by the slack tolerances |
    | Admitted scene 2 | 87 | trips |
    | Admitted scene 1 | 132 | trips |
    | Placed two-row antiparallel pair | 1710 | trips |

  - **What the two sweeps return.** On the two-row case (unit masses) they return λ = (0.0239, 0.0482) N·s and 0.024 m/s, which is bounded. Over every rise stop measured, the sweeps return at most 0.36 of G.
  - **The margins carry over to the delivered engine.** The fair scene, R2 (`MixedPile`) and the columns contain no hollow collider, and both contact changes below run only for hollow pairs.
  - **Acceptance.** Static wedges down to 0.02° do not reproduce the fling (rise/G at most 3·10⁻⁵). The narrowest real path is therefore scene 1's captured Push view. `StoppedSolveTests.APushFaceMinimiserFasterThanItsRowGapsAllowEndsByTheStopRuleAndLaunchesNoPart` asserts one rise stop and a return within the Launch bound (defect: 8.45 m/s). `ASeriesChainPushedOffASupportKeepsItsFaceMinimiserAtTheSumOfItsGaps` is the control.
- **Item 2, the tunnelling control: hollow-specific.**
  - Solids hold. A thin box, thin disc, solid cylinder and thin tube were dropped onto a thin plate (half-thickness 1/512 m) and a thick box (half 0.2 m), against static and dynamic partners. The drops were at 0.1 and 3 m/s, tumbling or rolling. All 64 rows stay above their lowest legitimate height, measured in the plate's frame (`probe-r48-tunnelling-control.log`). An earlier world-frame reading showed four dynamic-plate rows 8 to 11 mm deep. That was the plate's tilt, not a pass-through.
  - The velocity margin reaches the hollow query: scene 7's trace has speculative rows with gaps up to 14 mm. But `CollideHollow` reduced each hollow pair's candidates to four points by area alone. The trace shows a newly reached region of the falling wall arriving already saturated at −t/2 one substep after the reduction dropped it.
  - Two of the brief's prescribed checks were answered only indirectly: whether the hollow pair receives §5.2 item 4's swept test, and a direct trace of the velocity margin through `SupportingFeaturePairs` at scene 7's crossing ticks. The only evidence is the speculative rows of up to 14 mm. The swept test for hollow pairs remains unverified, and thin-wall hollow pairs above 4.4 m/s are unmeasured against the 64 m/s Tunneling row.
  - The fix: a hollow pair keeps every candidate (Hollow SDF §3; Physics Core §5.2 item 3). Afterwards, scenes 6 and 7 go deeper than t/4 by the query's own reading on 2 ticks each, never past 3t/8. The other scenes never pass t/4.
- **Item 3, opposing normals within the envelope: present, fixed.** Scene 1's antiparallel pair comes from both faces of one wall at depth t/2. `SupportingFeaturePairs` now takes a feature only within the 0.2 mm contact allowance of the target's own distance at the witness; a deeper feature is the far face. With this rule, scenes 1 and 2 rest at 499.8 mm with no rise stop.
- **Per-scene table** (`ThinWallHollowContactTests`). The crossing oracle samples each part's mid-wall at 256 × 32 points, t/2 clear of the rims, against the other part's exact `HollowSolid.Distance`; the end-on rows also bound the centre height at t/2 inside the end. The parent column was measured with a 5 mm rim band; the parent's three crossings were gross. An energy oracle was tried and removed, because it read 0 J on scene 2's known 6.59 m/s fling at the parent. So these rows do not cover flinging; the rise-bound fixture does.

  | Drop | `ac57412d` | Candidate |
  | --- | --- | --- |
  | Coaxial 4.4 m/s onto static | crossed at tick 3, sank to 282 mm (218 mm inside) | holds, rests at 499.8 mm |
  | Coaxial 4.4 m/s onto dynamic | holds | holds, 499.8 mm |
  | Rim offset 2 mm, 4.4 m/s | holds | holds |
  | Rim offset 2 mm, 1 m/s | holds | holds |
  | Tilted spinning 2 m/s onto static | holds | holds |
  | Tilted spinning 2 m/s onto dynamic | crossed at tick 6 | holds |
  | Sideways spinning 3 m/s onto the end | crossed at tick 10 | holds; slides off the rim and falls beside it, no crossing |
  | Frustum coaxial 4.4 m/s | holds | holds |
  | Frustum tilted spinning 2 m/s | holds | holds |

- **Cost.** On the 16-part scene, 182.93 ms per tick over 240 ticks (Debug, median of 5), against 177.72 ms and the 195.49 ms cap (`cost-r48.log`). The rise check runs on every Push solve, and every hollow pair now keeps all its candidates.
- **Records.** Owner decision 24am added and 24al reworded. 24al now covers only the drops measured, up to 4.4 m/s; it no longer claims every speed up to the tunnelling bound. The Solver Annex stop rule states the rise bound, and the Push-Out Speed row cites it. §5.2 item 3 and Hollow SDF §3 state the far-face rule and the unreduced hollow manifold. The epics' diagnostics read counts rise stops.
- **Scoped runs.** `scoped24.log` (rise bound and far-face, reduction kept): `AFrustumSlidesLevelAndARingRestsOnATubeEnd` turned at 0.73 mrad/s against its 0.7 bound. With the final variant it passes (`scoped25.log`, `rows-r48n.log`); no bound was changed.
- **Process slip.** One `sed -i` edited the throwaway probe outside Anvil and the Edit/Write rule. It changed only a log label in a file that was later deleted.
- **Gates.** The end-on nesting bound and the oracle's rim band are t/2 from the test's own wall, per Temporary Penetration; both were 5 mm before review. `scoped26.log`: 83/83, Skipped 0. `rows-r48q.log` (t/2 band): nine of nine hold.
  - **Full round 15** (`full-round-15.log`) had 3 failures; all three are fixed.
    - The two static-gate tests failed because the round's script omitted the tool builds' binary logs. The script was corrected, not the tests.
    - The half-precision guard flagged the test constant `Half`, now `HalfLength`.
  - **The maintainability gate** reported `ExactRowSolver.Solve` at complexity 30. The stop-rule ending moved into `Finish`.
  - **Full round 16** (`full-round-16.log`): WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8330/0/8330. Builds had 0 warnings and 0 errors. Maintainability: PASS, 0 violations.
  - **Full round 17** (`full-round-17.log`), on the final sources after the rim band became t/2: the same totals, 0 failed, Skipped 0, 0 warnings and 0 errors. The maintainability gate excludes test projects, so round 16's PASS stands. `git diff --check 9b8b9183`: clean.

## E17 — review pass 5 of `613bf23f`: narrowed by deletion, decided by measurement (14 December 2026, implementation owner)

Raw logs are in `.tools/initial-overlap-refusal-evidence/`: `p5-step0-parent.log`, `p5-step0-head.log`, `p5-step1-norise.log`, `p5-step2-reduced.log`, `p5-step2-hollowonly.log`, `p5-fast.log`, `p5-step3-head.log`, `p5-step3b-head.log`, `p5-parent-probe.log`, `p5-att1-probe.log`, `p5-beside-e2554587.log`, `p5-beside-ac57412d.log`, `cost-p5.log`. Earlier kernels were measured in a scratch worktree at their commits, `ac57412d` (attempt 3) and `e2554587` (attempt 1), with untracked copies of the new rows; those are historical commits, not mutants. The throwaway cost probe (`ZzCostProbe.cs`, the E13/E14 scene) was validated, created, run and removed with `git add` + `git rm -f`. This continues attempt 4; WIP commits `1ba30f8c`, `d48f6d30`, `449f4661` and `5aded914` precede the squash.

- **Step 0, no-fling assertions** (`ThinWallHollowContactTests`). Each drop now bounds per-tick displacement beyond the faster end speed carried over the tick at half the 17.6 mm fling, and unpaid speed under §7 Launch (0.49 m/s), read as the speed the parts' largest mechanical-energy gain would give one unit-mass part, the worst case (a first version shared the gain over the moving parts, √2 looser on two-body rows; corrected after the pre-squash audit, with no row changing, since none gains energy); the unspun end-on rows (restitution 0) also bound upward speed directly, end above Touching − t/2, and lie within t/2 of Touching at rest (relative speed under 0.01 m/s) at 1 s. The first upward-speed bound applied to every row failed the tilted spinning rows at 2.3 to 2.45 m/s, paid by their spin (no energy gain on any row, either tree), so the direct bound is the end-on rows'. Two rows stand the lower tube on the bench under gravity (coaxial and tilted); the nine probe scenes keep their lower tubes as E16 measured them (static or floating), so their parent readings stay comparable. The parent column differs from E16's (coaxial onto static crossed at tick 1, not 3; tilted onto static at tick 6, not holding; tilted onto floating at tick 4, not 6). The scenes are unchanged; E16's parent table (`rows-at-ac57412d-2.log`, 14:24) was read before the oracle's rim band narrowed from 5 mm to t/2 (`rows-r48q.log`, 15:26, kept for round 17). The narrower band samples each mid-wall nearer its ends, where an end-on landing crosses first, so the same runs read crossings earlier and on one more row. E16's counts used the earlier oracle.

  | Drop | `ac57412d` | Pass-5 candidate |
  | --- | --- | --- |
  | Coaxial onto static | crossed at tick 1; 21.2 mm beyond speed in a tick; lowest 282 mm | holds; rests at 499.8 mm |
  | Coaxial onto floating | holds, but 9.0 mm beyond speed in a tick; held 14.5 mm above the end at 1 s | holds; rests at 499.8 mm |
  | Coaxial onto standing | crossed at tick 19; 6.3 mm beyond speed; sank 75 mm | holds; rests at 499.8 mm |
  | Rim offset 2 mm, 4.4 and 1 m/s | hold | hold |
  | Tilted spinning onto static | crossed at tick 6 | holds |
  | Tilted spinning onto floating | crossed at tick 4 | holds |
  | Tilted spinning onto standing | crossed at tick 4 | holds |
  | Sideways spinning onto the end | crossed at tick 10 | holds |
  | Frustum coaxial; frustum tilted spinning | hold | hold |
  | Head-on, 25 m/s each (50 m/s closing) | not run | holds; rests at 499.8 mm |

- **Step 1, the rise bound deleted.** The trigger (`RiseBounded`, `WithinRise`, `Finish`), `ExactSolveEnd.RiseStop`, `KernelResult.RiseStops`, `SolveRecord.RiseStops`, `SolverDiagnostics.RiseStops`, the fixture `hollow-coaxial-push-rise.view` (validated delete + `git rm`), both `StoppedSolveTests` rows and their summary sentence, and the Annex trigger text. The four Rows files match `9b8b9183` exactly. All eleven drops held (`p5-step1-norise.log`): no crossing, at most 1.389 mm per tick beyond committed speed (tilted onto static), no energy gain, end-on rows at rest at 499.8 mm. So the deletion is the candidate (coordinator ruling 48a withdraws 48). The Annex records that nearly dependent rows with disagreeing targets can give an unbounded Push face minimiser, that no admitted scene produces it after the far-face rule, and that `ENGINE-TUNNEL-QUALIFICATION` owns it (a face that outruns its rows is a path through a thin wall, which that story's scenarios measure); the Push-Out Speed row states the limit instead of claiming the rise bound. EF-1 and EF-2 lapse with the code; EF-2's slider and damped disc were not measured.
- **Step 2, the manifold.** Main's `ReduceSideManifold` restored for every non-sphere partner, with the far-face rule kept (`p5-step2-reduced.log`): four drops crossed, tilted onto static, floating and standing at ticks 6, 4 and 4, and sideways at tick 10, the parent's ticks; the end-on rows held. `AFrustumSlidesLevelAndARingRestsOnATubeEnd` also failed (0.73 mrad/s against 0.7). So a manifold between two hollow colliders stays unreduced, and plane, box and cylinder partners are reduced as on main (`CollideHollow`: `kind != Sphere && !IsHollow(partner.Shape)`). The property reason, true for each pair it covers, is in Physics Core §5.2 item 3 and Hollow SDF §3 (coordinator ruling 49). Hollow-named tests, 444 of them, pass (`p5-step2-hollowonly.log`). The tilted drop onto a standing tube now leaves at up to 3.46 m/s upward, spin-paid (no energy gain).
- **Step 2, the colliders counted as hollow.** The ball: a 0.34 m sphere and a seam torus (R 0.336 m, tube 0.014 m). The baseball: a 0.26 m sphere and a seam torus (R 0.256 m, tube 0.014 m). The weight: two cylinders and three tori. All three are `KinematicMode.Dynamic` payloads that roll, launch, drop or hang in ordinary play. The other parts with hollow colliders are Static. (Corrected in E18 from a bundle scan of every `Dynamic` body: the weight's tori are a hook ring (R 0.14 m, tube 0.0175 m) and two rim rings (R 0.3558 m, tube 0.0075 m), none at a solid's pose, so "each torus shares its body's pose with a solid", written here first, was wrong; and the linear pusher's slider head, a `Dynamic` slider body, carries a torus too.)
- **Step 3, coverage.**
  - a. `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy` (main's name back): on the nine clear rows the kinetic energy, spin included, stays at most 0.125 + 0.0156 J every tick, against the one-body impulse's 0.156 J. It passes; no tree measured here gained energy on any row, so it is a guard on the solver's exchange, named by its defect.
  - b. End bound 4 mm, half attempt 1's 8.2 mm two-frustum stall (E13). The same stall's 3 to 4 mm for a tube against a frustum is inside it; the test says so.
  - c. `APartStandingBesideATubeStaysAtRest` (tube, frustum): horizontal drift and turn from admission over 5 s, within §7 Creep (0.167 mm). Measured 0 m and 0 rad on this kernel, on `ac57412d` and on `e2554587`; parts sleep. A first version observed 1 s to 5 s; it was moved to observe from admission, because a push-apart, the predicted defect, would finish before 1 s.
  - d. Split into `AFrustumSlidesLevelAcrossATubeEnd` and `ARingRestsOnAStandingTubeEnd`, unchanged assertions.
  - e. A1 rows: identical tubes side by side at centres 1.99988 m (0.12 mm in, refused) and 1.99992 m (0.08 mm in, admitted); the 2.0001 m row's summary now claims only a proximity guard.
  - f. `CoaxialThinTubeEndsGiveNoOpposedContactsAtOneWitness`: coaxial thin tubes, the upper end sunk 1, 3 and 3.5 mm, read through `HollowContactQuery.Measure` at the 4 mm margin; two contacts within one wall thickness may not dot below −0.5.

    | Depth | `e2554587` | `ac57412d` | Candidate |
    | --- | --- | --- | --- |
    | 0.5 to 1.9 mm | 21–22 contacts, 0 opposed | 12–14, 0 opposed | 7–8, 0 opposed |
    | 2.5 mm | 26, 4 opposed (dot −1) | 10, 0 opposed | 0 contacts |
    | 3 and 3.5 mm | 39, 22 opposed (dot −1) | 15, 6 opposed (dot −1) | 0 contacts |

    The candidate has no contact past t/2 end on; recorded as a Hollow SDF §3 limit owned by `ENGINE-TUNNEL-QUALIFICATION`, and the runtime keeps every end-on landing at 0.2 mm. The row keeps 1 mm (contacts required), 3 and 3.5 mm.
  - g. The fastest speed: the springboard stores at most ½ · 1200 N/m · (0.2 m)² = 24 J (`SpringboardElementDeclaration`, stiffness and initial-compression maxima); wholly given to the lightest moving part with a hollow collider, the 0.15 kg baseball, that is 17.9 m/s, above the Toy cannon's 12 m/s target speed (`CannonElementDeclaration`) and the linear pusher's 4 m/s. A fall through the bench volume's 9.46 m (`PlacementPose.Within`: y ≤ 9 m; bench at −0.46 m, `WorkshopConstruction.WorkbenchSurface`) under the 16 m/s² combined field bound (Physics Core §6; Workshop gravity is 9.81 m/s²) gives √(17.9² + 2 · 16 · 9.46) = 25.0 m/s. Two such parts head on close at 50 m/s. That is the most one energy source plus a fall gives; a heavier part can pass a lighter one up to (1 + e) times its speed in a collision, which is not counted and falls in the deferred scope above 50 m/s. The 50 m/s head-on row holds (a 25 m/s coaxial drop onto a static tube also held in the probe and was not kept). Above 50 m/s, hollow pairs join `ENGINE-TUNNEL-QUALIFICATION`'s contract (epics), `engine-design-gap.md` item 17 and `deferred-work.md` (`hollow-pair-tunnel-scope`).
- **Step 4, records.** 24al: the owner's choice (fix in this slice) is separated from the coordinator's ruling (one rule; admission reads depth, the runtime solves opposing witnesses), and "every depth a Run can reach" and the envelope claim are replaced by the measured recovery (under 2 mm by tick 20 from 20 mm) and drops (to 50 m/s, rest at 0.2 mm). 24am: ruling 48 withdrawn by 48a, ruling 49 named. Triage pass 5 rejects the coincident-identical depth reading (unreachable; a §3 limit with its owner) and merging only agreeing normals (no harm shown; a second merge rule).
- **Cost.** 182.74 ms per tick, median of five over 240 ticks, Debug, on the E13/E14 scene (`cost-p5.log`), against the 195.49 ms cap.
- **Gates.** Each WIP commit's hook ran its scoped 151 tests, 0 failed, Skipped 0.
  - **Full round 18** (`full-round-18.log`), on `adaa9296`: WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8339/0/8339; builds 0 warnings, 0 errors. The main project's +9 over round 17: two `StoppedSolveTests` rows removed; three drop rows, three far-face rows, two side-by-side rows, one fact from the split and two A1 straddle rows added.
  - **Maintainability** (`maintainability-p5.log`): PASS, violations 0 (metrics 0, coupling 0). `git diff --check 9b8b9183`: clean.
- **Pre-squash audit.** Five corrections followed round 18: the unpaid-speed worst case above; the parent-table note above; ruling 49's reason restated as the property every `IsHollow` member (tube, frustum, torus) shares, non-convexity, since the thin-wall wording did not fit the seam tori (Physics Core §5.2 item 3, Hollow SDF §3, spec R7, the code comment); the coincident identical reading added to `ENGINE-TUNNEL-QUALIFICATION`'s contract, `engine-design-gap.md` and the deferral; and the 50 m/s claim limited to one source plus a fall. The scoped thin-wall rows passed 15/15 first.
  - **Full round 19** (`full-round-19.log`), on `80c726d5`: the same totals as round 18, 0 failed, Skipped 0; builds 0 warnings, 0 errors. **Maintainability** on that tree (`maintainability-p5b.log`): PASS, violations 0. `git diff --check 9b8b9183`: clean.
- **Process slip.** The squash message `commit-msg-5.txt` (gitignored evidence) was written before its Anvil validation; it was validated afterwards with identical content (allow).

## E18 — review pass 6 of `cf22de36` (14 December 2026, implementation owner)

The coordinator's twelve-item repair brief (spec Spec Change Log 11, Pass 6 triage). Raw logs are in `.tools/initial-overlap-refusal-evidence/`: `p6-thinwall.log`, `p6-thinwall-zz.log`, `p6-thinwall-zz2.log`, `p6-parent.log`, `p6-convex.log`, `p6-bundle-scan.log`, `p6-convex-weight.log` and `p6-weight-variants.log`. Two throwaway probe files were created and deleted in this pass and never committed. `ZzP6Probe.cs` held the bundle scan, the bore scenes and the weight scenes. `ZzP6Parent.cs` held the drop readings on `ac57412d` and ran in a scratch worktree at that commit, which was then removed.

- **P6-1, the fling check.** The first replacement (`p6-thinwall.log`) gave a contact tick only its exit speed, but read the entry travel before the contact as fling: 5.2 mm on the coaxial rows, 8.7 mm on the tilted standing row, inside the 8.8 mm bound but not because no fling occurred. The diagnostic (`p6-thinwall-zz.log`) showed each such tick moved along its approach: TiltedSpinningOntoStanding tick 92 moved 17.8 mm at an entry of 3.08 m/s (25.6 mm per tick). The second version (`p6-thinwall-zz2.log`, `p6-parent.log`) read the displacement's distance from the segment from no move to the entry velocity × T, less the exit speed × T. The pre-squash advisor audit found that exit-speed term to be an allowance in every direction: the sideways row's tick 9 left at 3.42 m/s, about 28 mm. Round 20 was stopped before it finished.
  - The final check reads the displacement's distance from the triangle {0, entry velocity × T, exit velocity × T}: moving at the entry velocity, then the exit velocity, each for part of the tick, or stopping short. Semi-implicit free-flight substeps land exactly on the far edge (4 substeps: v_in·T + 10·g·h², the edge point at 10/16).
  - This kernel (`p6-thinwall-triangle.log`): the end-on rows read 0.000 mm, except the coaxial standing row at 0.200 mm (tick 1, the lower tube settling 0.2 mm onto the bench at zero speed). The other rows read FrustumTiltedSpinningOntoStatic 0.422, SidewaysSpinningOntoEnd 0.329, TiltedSpinningOntoDynamic 0.980, TiltedSpinningOntoStanding 0.990 and TiltedSpinningOntoStatic 1.440 mm, against 8.8 mm. The axial separation on the end-on rows was at most 0.4998002 m, never above Touching (0.5 m). The axial separating speed was at most 7.6·10⁻¹⁹ m/s. Energy gain was 0 J on every row.
  - Parent `ac57412d` (`p6-parent-triangle.log`), the same check: CoaxialOntoStatic 21.515 mm (tick 54), 3.2 mm above Touching; CoaxialOntoDynamic 9.043 mm (tick 1), 23.5 mm above; CoaxialOntoStanding 39.446 mm (tick 1), 37.8 mm above. The tilted and sideways rows read 1.02 to 2.28 mm. They crossed instead, which the crossing oracle catches, so this check has caught a fling only end on.
  - No row flings on this kernel, so the brief's STOP condition is not met.
- **P6-2.** Readings are above. The tilted rows' separating speeds (2.4 to 3.5 m/s, paid by spin) are not asserted.
- **P6-6, a solid across a thin bore** (`p6-convex.log`, then the acceptance row). A static tube (radius 0.5 m, wall 1/256 m, 10 m long, standing) holds a box (half-extents 0.49204 × 1/16 × 1/16 m) or a cylinder (radius 1/16 m, half-length 0.49204 m, lying across) at its centre, the outermost points 0.1 mm inside the bore. Each is driven at 4.4 m/s along X into one wall, or sliding 4.4 m/s down the bore under gravity, for 1 s.
  - Deepest point past the bore while the part lies wholly inside the tube: box driven 0.570 mm, box sliding 0.435 mm, cylinder driven 0.196 mm, cylinder sliding −0.100 mm. The sliding cylinder never pressed outward in that window. The probe's wider window, y from −0.9 to 8.9 m, read 0.142 mm at tick 117.
  - The bound is t/2, 1.95 mm. It holds, so ruling 49's non-convexity reason was withdrawn.
- **P6-12, the bundle scan** (`p6-bundle-scan.log`). The scan covers every body of every bundle entry: the root, which is `Dynamic` iff `Mechanical.KinematicMode` is `Dynamic`, and the slider and hinge bodies, which are always `Dynamic`. It lists each hollow collider and the body's solids.
  - ball (root): Torus R 0.336, tube 0.014, at the origin; Sphere r 0.34 at the origin. The torus centreline lies inside the sphere.
  - baseball (root): Torus R 0.256, tube 0.014; Sphere r 0.26, both at the origin. Inside.
  - linear_pusher (slider body 1): Torus R 0.245, tube 0.01, at the origin; Sphere r 0.25 at the origin, and a Box at (−0.125, 0, 0). Inside.
  - weight (root): Torus R 0.14, tube 0.0175, at (0, 0.577, 0), rotated 90° about X (the hook ring). Two Tori R 0.3558, tube 0.0075, at (0, 0.186, 0) and (0, 0.372, 0) (rim rings). The solids are a Cylinder r 0.35166, half 0.27926 at (0, 0.279, 0), and a Cylinder r 0.36, half 0.025 at (0, 0.0517, 0). None of the tori is at a solid's pose. The hook ring's lower arc lies inside the main cylinder, whose top is 0.019 m below the ring's centre, with a ring radius of 0.14 m. Each rim ring's inner edge (0.3483 m) lies 3.4 mm inside the cylinder's side.
  - Every other part with a hollow collider is Static: ball_detector, bumper, cannon, fan, funnel, pipe, pipe_bend_45, pipe_bend_90, powered_gate, pressure_plate, pulley, rope_anchor, windmill, wound_spring.
  - So "a solid on the same pose" is false for the weight. The property that holds for all six is that each hollow collider lies partly inside a solid of its own body.
- **P6-12, the weight's coincident hook rings** (`p6-convex-weight.log`, `p6-weight-variants.log`). Two weights (gravity 0) are set up with the second turned 180° about Z and raised 2 × 0.29784 m, so their hook rings coincide and their main cylinders are 37 mm apart.
  - With all colliders: refused, `InitialInterpenetration`.
  - With no tori: admitted.
  - With the hook ring on the first weight only: refused.
  - With the hook ring on the second weight only: refused.
  - So the refusal comes through a ring and the other weight's cylinder. That is the geometric property now stated in Hollow SDF §3.
- **P6-10, the straddle rows.** `Yaw` (0.137 rad about Y) is applied to both tubes, so a world-X offset puts the deepest point at local azimuth ±0.137 rad. A 33-point grid cell is 0.196 rad wide, so that point lies 0.30 of a cell from the nearest node, off the grid. The rows are not moved.
- **P6-5.** `docs/testing-guidance.md` (defined interfaces, lines 15 to 32; the diagnostics read, lines 39 to 44; row counts, line 89) exposes no per-manifold contact count. No test was added, and the item is returned to the coordinator.
- **Scoped runs.** ThinWall 16/16 with the bore rows, the drop theory 12/12 on the second check, and ThinWall 16/16 on the final triangle check (`p6-thinwall-triangle.log`). `ZzP6Parent.cs` ran on `ac57412d` once per check version. Each time its scratch worktree was removed without force after the probe file was deleted.
- **Gates.**
  - Each WIP commit's hook ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 20** (`full-round-20.log`) ran on `856d32a8`. A first start on `1df09c9a` was stopped when the triangle check replaced the second version.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340.
    - Builds: 0 warnings, 0 errors.
    - The main project gained one test over round 19: three query rows deleted, four bore rows added.
  - **Maintainability** (`maintainability-p6.log`): PASS, violations 0.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed. The only production change since `cf22de36` is the `CollideHollow` comment. `WorkshopPhysicsLawHollowTests` plus `InitialOverlapAdmissionTests` plus the weight variants: 249/249.

## E19 — review pass 7 of `d18418bf` (14 December 2026, implementation owner)

The coordinator's pass-7 brief: P6-5 and P6-10 decided, P7-1 to P7-10 to fix, narrowed to text corrections and deletions before tests, with only the named tests added. Spec Change Log 12 and the Pass 7 triage table record the rulings. Raw logs are in `.tools/initial-overlap-refusal-evidence/` (`p7-*`).

- **P7-2, the angular check** (`FlingMeter.Turn`). Each moving part's per-tick rotation angle, 2·asin of the relative rotation's vector part, less max(|ω_entry|, |ω_exit|)·T, times the rim radius √(0.5² + 0.25²) = 0.559 m; bound 8.8 mm, half the 17.6 mm fling. On this kernel (`p7-thinwall-1.log`, `p7-scoped-2.log`): 0.000 mm on every end-on row, 0.018 (TiltedSpinningOntoStatic), 0.058 (TiltedSpinningOntoDynamic), 0.023 (TiltedSpinningOntoStanding), 0.004 (SidewaysSpinningOntoEnd) and 0.018 mm (FrustumTiltedSpinningOntoStatic). The travel readings are unchanged from E18: at most 1.440 mm.
- **P7-1, the 3 mm row** (`ACoaxialThinTubeWrittenThreeMillimetresIntoAnotherIsNotFlung`). Two dynamic gravity-free coaxial tubes, admitted 5 mm clear, the upper written 3 mm end on into the lower (`LawWorld.Place`), stepped 120 ticks. This kernel: 0.000 mm off travel, 0.000 mm rim turn, largest axial separating speed 0 m/s, highest centre 0.49700022 m (`p7-scoped-3.log`), 3 mm below Touching throughout: there is no contact at that depth, the end-on limit. No fling, so the STOP condition is not met. After the advisor audit the row also asserts the end-on rows' height bound (never above Touching + 8.8 mm): a push spread over several ticks, each short of the per-tick checks, would lift the upper tube, as `ac57412d`'s 24.3 mm shows below.
- **`ac57412d` probe** (`p7-probe-ac57412d.log`). `ZzP7Probe.cs`, written into a detached scratch worktree at `ac57412d`, ran the twelve drop scenes and the 3 mm scene with the same meters; that kernel has neither thin-wall rule (no far-face rule, every hollow manifold reduced). The probe file was deleted after a validated delete and the worktree removed without force. Highest is the upper centre's largest axial height above Touching, an end-on reading only.

  | Row | travel (mm) | rim turn (mm) | separating (m/s) | highest above Touching (mm) |
  | --- | --- | --- | --- | --- |
  | CoaxialOntoStatic (crossed, E18) | 21.515 | 16.271 | 0.152 | 3.2 |
  | CoaxialOntoDynamic | 9.043 | 5.739 | 0.055 | 23.5 |
  | CoaxialOntoStanding (crossed, E18) | 39.446 | 19.874 | 0.113 | 37.8 |
  | FastCoaxialHeadOn | 9.100 | 5.750 | 0.061 | 23.6 |
  | RimOffsetFastOntoStatic | 0.212 | 0.004 | 0 | −0.2 |
  | RimOffsetSlowOntoStatic | 0.173 | 0.022 | 0.0005 | −0.2 |
  | FrustumCoaxialOntoStatic | 0.109 | 0.000 | 0.025 | 0.6 |
  | TiltedSpinningOntoStatic (crossed) | 1.622 | 0.055 | 2.459 | — |
  | TiltedSpinningOntoDynamic (crossed) | 1.154 | 0.072 | 3.108 | — |
  | TiltedSpinningOntoStanding (crossed) | 1.021 | 0.101 | 1.728 | — |
  | SidewaysSpinningOntoEnd (crossed) | 2.282 | 0.003 | 0.596 | — |
  | FrustumTiltedSpinningOntoStatic | 0.466 | 0.000 | 2.382 | — |
  | 3 mm end on | 3.699 | 18.212 | 0 | 24.3 |

  The 3 mm row fails the turn check (18.2 > 8.8 mm) and the height bound (24.3 > 8.8 mm) there, and passes the travel check; two coaxial drops fail the turn check as well as the travel check. These readings cannot separate the two thin-wall rules.
- **P7-3, the energy check's defect.** The exchange impulse sized on the line of centres (0.25 N·s) and applied along a witness normal turned θ: kinetic energy ½(0.375 − 0.25 cos θ), closing speed along the line of centres 0.5(1 − cos θ) ≥ 0, B's speed along it 0.25 cos θ, velocity sum unchanged. It creates energy over the 0.125 J start only above 60°, and the partner check misses it only above about 87.7°. At 75°: 0.155 J, B at 0.065 m/s; bound 0.125 + 0.030/2 = 0.140 J. Measured on this kernel: every clear row's largest kinetic energy is 0.1249999925 J, the start (`p7-scoped-2.log`). The failure message names the new defect.
- **P7-4, P7-5, P7-6.** The travel comment states the triangle as an approximation with its margin argued; the bore rows read 0.570 (box) and 0.196 mm (cylinder) over 120 of 120 observed ticks; the sliding rows are deleted, and the docs, kernel comment and R7 state the reduction split as P7-6 directs.
- **P7-7, the guard** (`CatalogueIntegrationTests.GuardEveryMovingHollowColliderIsEnclosedByASolidColliderOfItsBody`). It reads the committed `elements.bundle.json` and measured, each enclosed: ball body 0 collider 1, baseball body 0 collider 1, linear_pusher body 1 collider 2, and the weight's colliders 2, 3 and 4 at mass 0.25 and 8 kg, all tori: the six colliders of E18's scan, slider and hinge bodies included. The measure is admission's (`Interpenetrates` at `PlacementSlop`), applied to one body's colliders, which no defined interface reads against each other; it is recorded as a content guard. After the advisor audit it gained a positive control, as the testing guidance requires of a guard: the ball with its sphere collider removed yields exactly one unenclosed collider, `ball body 0, collider 0 (Torus)` (`p7-scoped-3.log`, passed). It was renamed with the `Guard` prefix of the existing guards (`GuardOnlyTheEventRingMemoryViewsTheRingAndEveryAccessorIsAtomic`, `GuardPoseMemoryIsOwnedOnlyByItsTypedProducerAndReader`).
- **Anvil.** Two writes went beyond the text validated before them and were validated as written afterwards (allow): the raw-quaternion entry in `deferred-work.md`, and the 3 mm row's height assertion.
- **Gates.**
  - Each WIP commit's hook ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 23** (`full-round-23.log`) ran on `76fdd9c9`, the final tree.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - Builds: 0 warnings, 0 errors.
    - The main project's count is unchanged from round 20: two sliding bore rows deleted, the 3 mm row and the guard added.
  - Superseded rounds:
    - Round 22 (`full-round-22.log`) ran on `0f13c544` with the same totals. The 3 mm row's height bound and the guard's positive control came after it.
    - Round 21 was started on `1fe02e08` and stopped during the main project's tests (the four tool projects had passed, `full-round-21.log`). The energy check's failure message and the guard's output still had to change.
  - **Maintainability** (`maintainability-p7b.log`, on `76fdd9c9`): PASS, violations 0.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed. The only production change since `d18418bf` is the `CollideHollow` comment.

## E20 — review pass 8 of `0f2b719c`

The coordinator's pass-8 brief (P8-1 to P8-6) and the Blind Hunter addendum (P8-7, P8-8, P8-3 and P8-4 widened). Forward-Only found no code violation; Element-Free gave a scoped Pass with no findings. Readings are from `p8-scoped-1.log` (61 tests: `ThinWallHollowContactTests`, `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy`, the guard and `InitialOverlapAdmissionTests`; 61 passed).

- **P8-1.** `RefreshCollider` (`WorkshopCollisionKernels.cs:209`) gives a collider whose local rotation has a zero vector part the body's quaternion, and both admission and the engine copy body quaternions raw, so the two paths agree. The `admission-raw-quaternion` entry is deleted from `deferred-work.md`, and triage row P7-10b now reads reject.
- **P8-2, the off-line check.** B's speed off the line of centres stays under 0.0625 m/s on every clear row: half the 0.125 m/s that the 0.25 N·s exchange gives along a witness normal turned 30°. It is asserted across the line in every row, and vertically only on the rows where both walls are symmetric about mid-height (a tube or a full-sweep torus). Readings, each the largest over both orders:

  | Row | Across (m/s) | Vertical (m/s) |
  | --- | --- | --- |
  | Tube/Tube | 4.5·10⁻⁸ | 3.6·10⁻¹⁶ |
  | Tube/Frustum | 6.3·10⁻⁸ | not asserted |
  | Tube/Torus | 6.7·10⁻⁸ | 0 |
  | Frustum/Tube | 4.5·10⁻⁸ | not asserted |
  | Frustum/Frustum | 5.0·10⁻⁸ | not asserted |
  | Frustum/Torus | 3.0·10⁻⁷ | not asserted |
  | Torus/Tube | 6.0·10⁻⁸ | 0 |
  | Torus/Frustum | 3.1·10⁻⁷ | not asserted |
  | Torus/Torus | 6.0·10⁻⁸ | 0 |

  The stop condition (a failure on HEAD) did not arise. The energy note now says that turns from 60° to about 67.7° create energy under the 0.140 J allowance (½(0.375 − 0.25 cos θ) = 0.14007 J at θ = 67.7°), which the off-line check reads.
- **P8-3 and P8-8, the guard.** A collider is named by its index in its body's baked list. The bodies measured must equal the Dynamic bodies whose baked lists declare an enabled hollow collider, read from `Colliders` and `MovingBodyColliders` directly: ball 0, baseball 0, linear_pusher 1 and weight 0, which matched. Each collider is posed by `InitialOverlapAdmission.Pose`, the function admission's own loop now calls; the guard's copy is deleted. The one step the guard still restates is the constructor call that turns a baked descriptor into a `ColliderDeclaration`, as the compiler's `AddGeometry` does, because that method is private to the compiler. All four positive controls named exactly one collider:
  - the ball without its sphere: `ball body 0, collider 0 (Torus)`;
  - the ball with its sphere shrunk to 0.30 m, short of the seam torus's inner edge at 0.322 m: `ball body 0, collider 1 (Torus)`;
  - the linear pusher's slider body with its sphere shrunk to 0.20 m, short of its torus's inner edge at 0.235 m: `linear_pusher body 1, collider 2 (Torus)`;
  - the weight with its lower hook ring's height rebound to 0.12 m per kg + 0.06 m (0.09 m at 0.25 kg, inside the cylinder's 0 to 0.272 m; 1.02 m at 8 kg, above its 0.864 m top): `weight body 0, collider 2 (Torus) at mass = 8`.
- **P8-4.** The 3 mm row and the drops onto a floating tube bound the axial separating speed at §7 Launch's 1 m/s² floor, 0.05 m/s, inside half a committed recovery push at v_push (0.15 m/s). Readings: 0 (3 mm row), 7.6·10⁻¹⁹ (CoaxialOntoDynamic) and 0 m/s (FastCoaxialHeadOn). On `ac57412d` (E19 probe) the two floating rows read 0.055 and 0.061 m/s.
- **P8-5.** The bore theory's note records why it has no inline control, under testing guidance rule 5.
- **P8-7, the fling bounds.** Each bound is half the smallest `ac57412d` reading (E19 probe) of its own quantity, in a scene the assertion is meant to catch:

  | Quantity | Smallest defect reading | Bound | Largest reading on this kernel |
  | --- | --- | --- | --- |
  | Travel off the triangle | 9.04 mm (CoaxialOntoDynamic) | 4.52 mm | 1.440 mm (TiltedSpinningOntoStatic) |
  | Rim turn beyond spin | 5.74 mm (CoaxialOntoDynamic) | 2.87 mm | 0.058 mm (TiltedSpinningOntoDynamic) |
  | Rise above the end | 3.20 mm (CoaxialOntoStatic) | 1.6 mm | −0.2 mm (every end-on drop); −3.0 mm (3 mm row) |

  No reading on this kernel exceeds its new bound, so the stop condition did not arise. Travel does not discriminate the 3 mm row (3.7 mm on `ac57412d`); its turn (18.2 mm) and rise (24.3 mm) do. The tilted, sideways, rim-offset and frustum rows read at most 2.3 mm travel and 0.1 mm turn on `ac57412d`. The crossing check carries the tilted and sideways rows; the rim-offset and frustum rows are regression rows.
- **P8-6.** The spec's acceptance cases list the guard, and Change Log 11's bore bullet names the renamed test and the narrowed claim. This pass adds Change Log 13 and the Pass 8 triage table.
- **Gates.**
  - Each WIP commit's hook (`e2a06652`, `43003b3c`) ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 24** (`full-round-24.log`) ran on `43003b3c`, the final tree but for this Gates text. It supersedes round 23, which predates the pass-8 changes.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - Builds: 0 warnings, 0 errors.
    - The main project's count is unchanged: this pass added assertions and controls to existing tests, no new test.
  - **Maintainability** (`maintainability-p8.log`, on `43003b3c`): PASS, violations 0. Required this pass because `engine/gpu/InitialOverlapAdmission.cs` changed.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed, because neither behaviour nor cost can change. `InitialOverlapAdmission.Pose` is an extract-function of the same statements, on the admission path. That path runs once, before any table is built, and is outside the timed tick loop.

## E21 — review pass 9 of `120a7de6`

The coordinator's pass-9 brief (P9-1 to P9-6). Forward-Only found no violation; Element-Free gave a scoped Pass with no findings. Readings are from `p9-scoped-1.log`: 66 tests (`ThinWallHollowContactTests`, `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy`, the guard, `InitialOverlapAdmissionTests` and the `WorkshopPhysicsCompiler` tests), all 66 passed.

- **P9-1, vertical speed in the frustum rows.** B's vertical speed is now asserted in every clear row. Where a frustum takes part the bound is 0.087 m/s: half-way between the 0.049 m/s that the frustum's taper legitimately gives and the 0.125 m/s of a 30° turn. The taper is atan(0.2) = 11.3°, from outer radius 1 m to 0.8 m over 1 m, and gives 0.25 sin 11.3° = 0.049 m/s. The other rows keep 0.0625 m/s. Readings, each the largest over both orders (across-the-line readings are unchanged from E20):

  | Row | Vertical (m/s) | Bound (m/s) |
  | --- | --- | --- |
  | Tube/Tube | 3.6·10⁻¹⁶ | 0.0625 |
  | Tube/Torus | 0 | 0.0625 |
  | Torus/Tube | 0 | 0.0625 |
  | Torus/Torus | 0 | 0.0625 |
  | Tube/Frustum | 0.0265 | 0.087 |
  | Frustum/Tube | 0.0265 | 0.087 |
  | Frustum/Frustum | 0.0147 | 0.087 |
  | Frustum/Torus | 0.0468 | 0.087 |
  | Torus/Frustum | 0.0468 | 0.087 |

  Every frustum row stays under the 0.049 m/s taper tilt, so the stop condition did not arise.
- **P9-2, the compiler's mapping shared.** `WorkshopPhysicsCompiler.Declare` declares one baked collider on a body. It covers the admitted shape, local pose, radius, half extents and participation, under the given identities. `AddGeometry` and the guard both call it. The guard's restated constructor is deleted, so the guard now goes through the compiler's declaration and admission's posing and overlap measure, with no copy of either.
- **P9-3.** The guard's summary no longer claims a control for every scope. Slider and hinge bodies share one enumeration, which the declaring-equals-measured equality covers. No committed hinge body declares a hollow collider, and the slider control exercises the shared enumeration.
- **P9-4.** The Solver Annex's "Limit of the Push face" now states the current bounds and where each comes from, in place of half the 17.6 mm fling: travel 4.52 mm and rim turn 2.87 mm, from `ac57412d`'s smallest readings; the rise above the end at §7 Launch's rise at the scene's limit gravity; and a gravity-free pair's separating speed at Launch's 0.05 m/s floor value.
- **P9-5, the rise bound from §7.** The rise bound is now §7 Launch's rise allowance, min(g_lim × 1.25·10⁻³ s², 1/64 m), at the scene's limit gravity (§3.1: g_lim = max(g, 1 m/s²), the rule that applies to every gravity-based bound of §7, Launch's rise included). That gives 12.3 mm where the lower tube is static or stands under gravity, and 1.25 mm at the floor where a tube is gravity-free (the floating-lower drops and the 3 mm row). Each recorded fling reading on `ac57412d` (E17, E19) is caught as follows:

  | Scene | Rise bound | Rise on `ac57412d` | Caught by |
  | --- | --- | --- | --- |
  | CoaxialOntoStatic | 12.3 mm | 3.2 mm (under the bound) | the crossing check (crossed at tick 1, E17), the nesting check (218 mm inside), travel (21.5 mm) and turn (16.3 mm) |
  | CoaxialOntoStanding | 12.3 mm | 37.8 mm | rise, travel (39.4 mm) and turn (19.9 mm) |
  | CoaxialOntoDynamic (floating) | 1.25 mm | 23.5 mm | rise, travel (9.04 mm), turn (5.74 mm) and floor launch (0.055 m/s) |
  | FastCoaxialHeadOn (floating) | 1.25 mm | 23.6 mm | rise, travel (9.10 mm), turn (5.75 mm) and floor launch (0.061 m/s) |
  | 3 mm row | 1.25 mm | 24.3 mm | rise and turn (18.2 mm); travel (3.7 mm) is under its bound |

  No recorded fling reading passes every check. Each scene's rise bound lies inside half that scene's own reading: 37.8, 23.5, 23.6 and 24.3 mm. The static row is the exception, and the crossing check carries it. This kernel reads −0.2 mm on every end-on drop and −3.0 mm in the 3 mm row.

  Neither the rise check nor the rest-height check is now redundant. On the floating rows, the 1.25 mm rise bound lies under t/2 (1.95 mm), so it already holds the rest height. On the static and standing rows, the rest check reads a hold between t/2 and the 12.3 mm rise bound. Its speed part reads rest on every row. Both are kept with their notes, and the rest check's comment says this.
- **P9-6, the close budget.** Spec Change Log entries 1 to 13 and the Review Triage Log for passes 1 to 8 moved verbatim into this run log ([Archive A](#archive-a-spec-change-log-1-to-13), [Archive B](#archive-b-review-triage-log-passes-1-to-8)). The spec keeps a one-line summary of each, with a link, and this pass's Change Log 14 and Pass 9 triage table. The spec is 7,896 words against the 8,000-word budget. A line-by-line diff confirms both archives match the moved spec text exactly.
- **Gates.**
  - Each WIP commit's hook (`33a29bab`, `38766dc1`) ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 25** (`full-round-25.log`) ran on `38766dc1`, the final tree except for this Gates text and the spec's Verification lines.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - Builds: 0 warnings, 0 errors.
    - The main project's count is unchanged: this pass changed assertions in existing tests and added no test.
  - **Maintainability** (`maintainability-p9.log`, on `38766dc1`): PASS, violations 0. This pass required it because `engine/gpu/WorkshopPhysicsCompiler.cs` changed.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed, because neither behaviour nor cost can change. `WorkshopPhysicsCompiler.Declare` is an extract-function of the same statements, on the compile path, outside the timed tick loop.

## E22 — review pass 10 of `28b207c7`

The coordinator's pass-10 brief (P10-1 to P10-4). Forward-Only found no violation; Element-Free gave a scoped Pass with no findings. Tests and records only, with no production change. Readings come from `p10-scoped-1.log`, which ran `ThinWallHollowContactTests` and `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy`: 27 of 27 passed.

- **P10-1, §7 Launch per body.** Pass 9's rise bound read §7 Launch's rise "at the scene's limit gravity", with 1.25 mm at the floor. That was mis-sourced in two ways:
  - §7 gives Launch's rise only to a body declaring at least 1 m/s². A body declaring less leaves at under 0.05 m/s and moves under 5 mm in the 0.1 s release hold.
  - §3.1's limit gravity belongs to a body, not to a scene.

  Each moving tube of an end-on row is now held by its own declared gravity, through one helper, `AssertNotLaunched`. The tube leaves its partner by the pair's axial separation.
  - **A tube declaring at least 1 m/s²** leaves at under `LaunchSpeed(g)`, 0.49 m/s, and its partner's centre stays within `LaunchRise(g)`, 12.3 mm, above the end. This covers the dropped tube in every row and a standing lower tube.
  - **A gravity-free tube** leaves at under 0.05 m/s and moves under 5 mm off its partner's end within any 0.1 s release hold (12 ticks, `HeldRise`). This covers a floating lower tube and both tubes in the 3 mm row. Separation below the end counts as at the end, so the 3 mm row's recovery to the end is no rise.

  The `under == Lower.Floating` selectors and `FloorLaunchRise` are deleted. The Annex sentence states the per-body rule.

  Two more parts of the per-body rule:
  - **The energy check.** It reads the whole gain as one unit-mass part's unpaid speed, and that part may be a gravity-free tube. So it is held to the lowest Launch speed among the moving parts: 0.05 m/s where a floating tube moves, 0.49 m/s otherwise. Every row reads a gain of 0 J.
  - **The hold reading starts at release.** It is seeded with the admitted, or placed, pose, so the first tick's step lies inside the first hold. `LawWorld.Initial` reads the buffer `Place` writes.

  Interpretations, for the coordinator:
  - **The hold check reads movement relative to the partner's end, clamped at the end, not the body's absolute movement.** After the 4.4 m/s drop, a correct kernel carries the floating tube along at about 2.2 m/s, roughly 220 mm per hold, so absolute movement cannot be what §7 bounds.
  - **Only the end-on rows run the per-body leaving and height checks.** The tilted, sideways and spinning rows bounce or roll off and return before them, as before. The energy check applies to every row.
  - **The 3 mm row has no whole-second height bound, as the brief directs.** A slow drift under 5 mm per hold would pass. The turn check still catches the recorded 18.2 mm defect.

  Readings on this kernel for the end-on rows:

  | Row | Tube declaring 9.81 m/s²: rise above the end / bound | Leaving speed / bound | Gravity-free tube: rise within one hold / bound | Leaving speed / bound |
  | --- | --- | --- | --- | --- |
  | CoaxialOntoStatic | −0.2 / 12.3 mm | 0 / 0.49 m/s | — | — |
  | RimOffsetFast, RimOffsetSlow, FrustumCoaxial (onto static) | −0.2 / 12.3 mm | 0 / 0.49 m/s | — | — |
  | CoaxialOntoStanding (both tubes declare gravity) | −0.2 / 12.3 mm | 0 / 0.49 m/s | — | — |
  | CoaxialOntoDynamic (floating lower) | −0.2 / 12.3 mm | 7.6·10⁻¹⁹ / 0.49 m/s | 0.000 / 5 mm | 7.6·10⁻¹⁹ / 0.05 m/s |
  | FastCoaxialHeadOn (floating lower) | −0.2 / 12.3 mm | 0 / 0.49 m/s | 0.000 / 5 mm | 0 / 0.05 m/s |
  | 3 mm row (both gravity-free) | — | — | 0.000 / 5 mm (highest −3.0 mm) | 0 / 0.05 m/s |

  Each recorded fling on `ac57412d` (E17, E19), and what catches it:

  | Scene | Per-body bounds | `ac57412d` | Caught by |
  | --- | --- | --- | --- |
  | CoaxialOntoStatic | dropped tube: 12.3 mm, 0.49 m/s | rise 3.2 mm, crossed at tick 1, travel 21.5 mm, turn 16.3 mm | crossing, travel, turn |
  | CoaxialOntoStanding | both tubes: 12.3 mm, 0.49 m/s | rise 37.8 mm, travel 39.4 mm, turn 19.9 mm | rise, travel, turn |
  | CoaxialOntoDynamic | dropped: 12.3 mm, 0.49 m/s; floating: 5 mm in the hold, 0.05 m/s | rise 23.5 mm, separating 0.055 m/s, travel 9.04 mm, turn 5.74 mm | the dropped tube's rise, the floating tube's leaving speed, travel, turn |
  | FastCoaxialHeadOn | as above | rise 23.6 mm, separating 0.061 m/s, travel 9.10 mm, turn 5.75 mm | as above |
  | 3 mm row | both: 5 mm in the hold, 0.05 m/s | rise 24.3 mm, turn 18.2 mm, travel 3.7 mm, separating 0 | turn |

  No recorded fling passes every check, so the stop condition did not arise. The rise within one hold was not recorded on `ac57412d`, so the hold check is not credited with any catch.

  All three height checks stay live:
  - The rise check reads the whole second, up to 12.3 mm.
  - The hold check reads a gravity-free tube's rise within any 0.1 s.
  - The rest check reads the end state, within t/2 and under the sleep speed.

  A tube that rises slowly to sit between t/2 and 12.3 mm at 1 s passes the first two and fails the rest check. An excursion gone again by 1 s passes the rest check, so the other two are needed. The rest check's comment says so.
- **P10-2.** The frustum's vertical bound is computed from `UnitHollow(Frustum)`: taper atan((r − top)/(2 · half-length)) = atan(0.2), bound (0.25 sin taper + 0.125)/2 = 0.08701 m/s. Readings are unchanged; the largest is 0.0468 m/s.
- **P10-3.** The spec's Architecture-guards line now states the shared slider and hinge enumeration, as the guard's summary does, and names the four controls.
- **P10-4.** The spec no longer makes the archived KEEP lists binding. A short "Rulings in force" list in the spec restates what still applies, and the archives say they are history only. Change Log 14 and the Pass 9 table moved verbatim into Archives A and B, each with a note that its rise bound was replaced. The spec is 7,987 words.
- **Gates.**
  - The WIP commits' hooks ran their scoped 151 tests: 0 failed, Skipped 0.
  - Round 26 ran on `a7de6d5b`, before the energy and release-seed fixes, and is superseded. `p10-scoped-2.log` re-read 27 of 27 after those fixes.
  - **Full round 27** (`full-round-27.log`) ran on `662bdf5d`, the final tree except for this Gates text and the spec's Verification lines.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - Builds: 0 warnings, 0 errors.
  - Maintainability: not run. No production code changed this pass, and the policy excludes test projects.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed, because only tests and records changed.

## E23 — review pass 11 of `4bd556a6`, narrowed by deletion

The coordinator's pass-11 brief (P11-1 to P11-6), narrowing the slice by deletion. Blind Hunter's pass-11 findings are all resolved by the brief: P11-2 covers the 3 mm row's slow ratchet, and the P11-1 deletions remove the hold-check notes, the floating rise placement, the standing duplicate and the energy-bound tightening. Tests and records only, with no production change. Readings come from `p11-scoped-1.log` (`ThinWallHollowContactTests` and `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy`): 27 of 27 passed.

- **P11-1, the launch machinery deleted.** Deleted:
  - `AssertNotLaunched`, `LaunchSpeed`, `LaunchRise`, `GravityFreeLeavingSpeed`, `GravityFreeHoldMovement`, `ReleaseHoldTicks` and `HeldRise`, with the release-hold reading;
  - every separating-speed check and every rise-above-the-end check;
  - the drop theory's energy-gain check with its `unpaidBound` selection, and the `Energy` helper.

  Kept: the crossing oracle, the nesting floor, `AssertNotFlung` (travel 4.52 mm, rim turn 2.87 mm) and the 1 s rest check, which is now one helper, `AssertAtRestOnTheEnd`, shared with the 3 mm row.

  Each fling recorded on `ac57412d` (E22's catch table) is still caught by the kept checks:

  | Row | Kept checks that catch it |
  | --- | --- |
  | Static | crossing (tick 1); travel 21.5 mm; turn 16.3 mm |
  | Standing | travel 39.4 mm; turn 19.9 mm |
  | Floating | travel 9.04 mm; turn 5.74 mm |
  | Head-on | travel 9.10 mm; turn 5.75 mm |
  | 3 mm row | turn 18.2 mm; the new rest check (P11-2) |

  The four drop rows are coaxial end-on rows, so each also passes the `if (!coaxial) return;` line and reaches the rest check. The deleted checks named no recorded fling that the kept checks miss.
- **P11-2, the 3 mm row at rest.** At 1 s the upper tube's axial separation must be at most Touching + t/2, with relative speed under the sleep speed. There is no lower bound, because at that depth the pair has no contact, the limit ENGINE-TUNNEL-QUALIFICATION owns. The check catches the recorded 24.3 mm rise and a slow ratchet (about 48 mm at 1 s). On HEAD it reads 0.49700022 m (3 mm below Touching) at a relative speed of 0 m/s, so it passes. Travel and turn both read 0 mm.
- **P11-3.** The Annex "Limit of the Push face" sentence now describes only the remaining checks:
  - the travel and turn bounds;
  - the crossing oracle;
  - at 1 s, every end-on row's upper tube no higher than t/2 above the end and below the sleep speed, the 3 mm row included;
  - the drops' nesting floor.

  The wording that makes the rest check one-sided was edited after round 28, a doc-only change. No test reads the file.
- **P11-4.** The frustum taper reads `MathF.Abs(Radius − Lanes.Z)`, so the bound holds for either taper direction. The unit frustum's value is unchanged at 0.0870 m/s.
- **P11-5.** The acceptance-table rows "D1, D2", "24al" and "24am, rulings 48a and 49" cite full round 28 (this entry).
- **P11-6.** Change Log 15 and the Pass 10 table moved verbatim into Archives A and B. Archive B's header now says history only. The spec adds Change Log 16, a Pass 10 summary and a Pass 11 triage line.
- **Gates.**
  - The WIP commit's hook ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 28** (`full-round-28.log`) ran on WIP `19c47371`, the final tree except for this Gates text, the spec's Verification line and the one-sided Annex wording.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - These are the same totals as round 27, because assertions were removed but no test method or row was.
    - Builds: 0 warnings, 0 errors.
  - Maintainability: not run, because no production code changed.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed, because only tests and records changed.

## E24 — review pass 12 of `0031be28`, the over-cut restored

The coordinator's pass-12 brief (P12-1 to P12-5) and the Element-Free addendum (P12-6).
- Blind Hunter and Verification Gap found that pass 11's deletion opened a gameplay gap. On the end-on rows the upper tube has gravity, so a hop, a committed rebound or a ratchet of pushes that settles before 1 s passed every check: about 20 to 51 mm of hop on a restitution-0 landing. The five tilted and sideways rows had no check that could fail on energy creation.
- Forward-Only: no violation.
- Tests and records only, with no production change. Readings come from `p12-scoped-1.log` (`ThinWallHollowContactTests` and `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy`): 27 of 27 passed on the first run, so no STOP condition triggered.

- **P12-1, the whole-run rise bound.** On the end-on drop rows, `highest`, the largest axial separation over the run, must be at most Touching + 12.3 mm (§7 Launch's rise at default gravity, as a literal).
  - Predicted defects: 37.8 mm onto a standing tube on `ac57412d`, and about 51 mm for a committed 1 m/s rebound off the restitution-0 end.
  - The floating and head-on rows (23.5 and 23.6 mm) are carried by travel and turn, so there the bound is an envelope check.
  - The hold, leaving-speed and per-gravity machinery stays deleted.
- **P12-2, one energy envelope on every drop row.** `Energy(part, gravity)` is linear and spin kinetic energy plus the potential of the part's own declared gravity, at unit mass and unit moments.
  - The check is `max_t (E(t) − E(t0)) < Σ_b m_b·g_b·(1/128 m)`, with E(t0) the admitted state before contact. That is §7 Island Energy's transient allowance, summed over the gravity-declaring parts; gravity-free parts add nothing.
  - The bound is 0.0766 J per such part (0.153 J on the standing rows), inside half of the 0.5 J per kg a 1 m/s relaunch carries, and no tighter than the design's transient allowance.
  - It is measured from E(t0), not from the lowest energy so far, and uses no per-body Launch speed.
- **P12-3, at rest on the end.** `AssertAtRestOnTheEnd` reads a `Seat` in the lower tube's frame and asserts three things:
  - the height is at most Touching + t/2;
  - the lateral offset is at most the start's offset + t/2;
  - the relative speed and the relative spin at `Rim` are each under the sleep speed. The speed half's defect is the kept 0.15 m/s recovery push.
  - It applies to the end-on drops and to the 3 mm row's upper tube.
- **P12-4, the Annex sentence.**
  - It now states that rest speed and spin are relative to the lower tube.
  - The depth floor and the rise bound apply to the end-on drops only.
  - The crossing clause covers the drops, outside the t/2 rim band.
  - The energy envelope is named.
  - "Never rose above the end" is backed by this entry for the drops and by E22 for the 3 mm row (its highest centre was 3 mm below the end).
  - The taper comment in `WorkshopPhysicsLawHollowTests` reads `|r − top|`.
- **P12-5, rejected.** The concern was a vacuous pass if the step callback never runs. `Step(120)` is a literal and the harness calls the callback every tick, so it has no consequence.
- **P12-6.** Every row of the spec's Acceptance-to-test table cites full round 29 (this entry). That includes the six that cited E15; A1's 33 rows are all in the round. Round 29 ran on the final test and production tree, so each row's cited tree has an empty diff to the candidate over its tests and their production closure.
- **Records.** Change Log 16 and the Pass 11 line moved verbatim into Archives A and B. The spec adds Change Log 17 and the Pass 12 triage lines.

Readings on this kernel (highest is the largest axial separation over the run; the energy excess is the most energy above the admitted state; offset and spin are at 1 s):

| Row | Highest centre | Energy excess / bound (J) | Lateral offset at 1 s (start) | Relative spin at the rim, 1 s |
| --- | --- | --- | --- | --- |
| CoaxialOntoStatic | 0.4998002 m | −9.73 / 0.0766 | 0 mm (0) | 0 m/s |
| CoaxialOntoDynamic | 0.4998002 m | −4.87 / 0.0766 | 0 mm (0) | 8.2·10⁻¹¹ m/s |
| CoaxialOntoStanding | 0.4998 m | −9.73 / 0.153 | 0 mm (0) | 0 m/s |
| RimOffsetFastOntoStatic | 0.4998002 m | −9.73 / 0.0766 | 2.000 mm (2.000) | 0 m/s |
| RimOffsetSlowOntoStatic | 0.4998002 m | −0.551 / 0.0766 | 2.000 mm (2.000) | 0 m/s |
| FrustumCoaxialOntoStatic | 0.4998002 m | −9.73 / 0.0766 | 0 mm (0) | 0 m/s |
| FastCoaxialHeadOn | 0.4998002 m | −625.0 / 0.0766 | 0 mm (0) | 0 m/s |
| TiltedSpinningOntoStatic | — | −0.00083 / 0.0766 | — | — |
| TiltedSpinningOntoDynamic | — | −0.00083 / 0.0766 | — | — |
| TiltedSpinningOntoStanding | — | −0.0028 / 0.153 | — | — |
| SidewaysSpinningOntoEnd | — | −0.00083 / 0.0766 | — | — |
| FrustumTiltedSpinningOntoStatic | — | −0.00083 / 0.0766 | — | — |
| 3 mm row | (not read) | (not read) | 0 mm (0) | 0 m/s |

- The tilted and sideways rows' largest excess is their first tick's integration loss: their energy never rises above the admitted state.
- The end-on rows' relative speed at 1 s is at most 9.85·10⁻⁵ m/s.
- The 3 mm row's centre at 1 s is 0.49700022 m, at a relative speed of 0 m/s.

- **Gates.**
  - The WIP commit's hook ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 29** (`full-round-29.log`) ran on WIP `7d232cd8`. That is the final tree except for this Gates text and the spec's Verification line, so no test or production file differs from the candidate.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - Builds: 0 warnings, 0 errors.
    - A1's theory declares 33 rows, and the round runs every test.
  - Maintainability: not run, because no production code changed.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed, because only tests and records changed.

## E25 — review pass 13 of `8f5f7828`

The coordinator's final pass-13 brief (P13-1 to P13-6).
- Forward-Only and Element-Free are clean.
- Blind Hunter, Verification Gap and Edge Case agree on the findings. All are test-design or records issues, with no gameplay defect.
- Tests and records only, with no production change.
- Readings come from `p13-scoped-1.log`: 27 of 27 passed on the first run, so the P13-5 STOP condition did not trigger.

- **P13-1, the energy check.** The reference stays the admitted state, Island Energy's t0.
  - The allowance is `Σ_b max(g_b, 1 m/s²)·(1/128 m)` at unit mass (§3.1's limit gravity), so a gravity-free part adds 0.0078 J. That gives 0.0766 J onto a static tube, 0.0845 J with a floating lower tube, and 0.153 J standing.
  - The note names energy creation: a Relax kick from a wrong witness or far-face normal, or a kept Push face. Its computed value is the measured Push face, 8.45 m/s faster than a 4.4 m/s coaxial drop's entry: ½(12.85² − 4.4²) ≈ 73 J per kg above the admitted state, where a correct contact leaves at most 0.
  - The note states plainly that the check does not detect a rebound at or below arrival speed.
- **P13-2, rebound on the five non-coaxial rows: recorded, with no assertion.**
  - Restitution 0 allows no rebound speed along whichever normal a row carries (§7 Contact Event Energy), the restitution pass this slice does not change.
  - Hollow–hollow rows go through that pass, and the end-on rows' rise bound fails a rebound (about 51 mm against 12.3 mm).
  - `WorkshopPhysicsLawHollowTests.ZeroRestitutionPackageControlDoesNotReturnImpactEnergy` covers restitution 0 against hollow surfaces.
  - An upward-speed check on the spinning rows would fail falsely, because friction turning spin into travel is paid energy.
  - This coverage is in the test note.
- **P13-3, spin.** Relative |ω_upper − ω_lower| must be under 0.02 rad/s, §5.3's angular sleep threshold. It is no longer converted to a speed at the rim.
- **P13-4.** The lateral rest bound is deleted. A tube sliding off the end drops past it, which the depth floor and the rest height catch, and the gravity-free 3 mm row has no lateral clearance to name.
- **P13-5, the at-rest window.** Height, relative speed and relative spin are each the maximum over the last 0.5 s (ticks 61 to 120, `Seat.Max`), not one sample at tick 120.
- **P13-6, wording.**
  - The class summary now says "rising more than §7 Launch's rise".
  - The Annex sentence names energy creation (not rebound), §5.3's relative speed and spin, the 0.5 s window and no lateral bound.
  - The E22 citation for the 3 mm row says it was measured on this kernel, with both rules.
- **Rejected.**
  - Edge Case #2: an unpaid 0.39 m/s gain is under §7 Launch's 0.49 m/s, so it is not a defect by design.
  - Edge Case #3: the sum over bodies is Island Energy's own form. A lift concentrated in one part is a rise quantity, not this check's.
- **Records.**
  - Change Log 17 and the Pass 12 triage moved verbatim into Archives A and B.
  - The spec adds Change Log 18 and the Pass 13 triage, and shortens the summaries for passes 10 to 12 to stay within budget.
  - Every acceptance row cites full round 30 (this entry).

Readings (energy excess over the admitted state against its bound; rest maxima over the last 0.5 s):

| Row | Energy excess / bound (J) | Height max | Relative speed max | Relative spin max |
| --- | --- | --- | --- | --- |
| CoaxialOntoStatic | −9.73 / 0.0766 | 0.4998002 m | 9.85·10⁻⁵ m/s | 0 rad/s |
| CoaxialOntoDynamic | −4.87 / 0.0845 | 0.4998001 m | 4.15·10⁻⁵ m/s | 1.5·10⁻¹⁰ rad/s |
| CoaxialOntoStanding | −9.73 / 0.153 | 0.4998 m | 0 m/s | 0 rad/s |
| RimOffsetFastOntoStatic | −9.73 / 0.0766 | 0.4998002 m | 9.85·10⁻⁵ m/s | 0 rad/s |
| RimOffsetSlowOntoStatic | −0.551 / 0.0766 | 0.4998002 m | 9.85·10⁻⁵ m/s | 0 rad/s |
| FrustumCoaxialOntoStatic | −9.73 / 0.0766 | 0.4998002 m | 9.85·10⁻⁵ m/s | 0 rad/s |
| FastCoaxialHeadOn | −625.0 / 0.0845 | 0.4998001 m | 4.15·10⁻⁵ m/s | 0 rad/s |
| TiltedSpinningOntoStatic | −0.00083 / 0.0766 | not end-on | not end-on | not end-on |
| TiltedSpinningOntoDynamic | −0.00083 / 0.0845 | not end-on | not end-on | not end-on |
| TiltedSpinningOntoStanding | −0.0028 / 0.153 | not end-on | not end-on | not end-on |
| SidewaysSpinningOntoEnd | −0.00083 / 0.0766 | not end-on | not end-on | not end-on |
| FrustumTiltedSpinningOntoStatic | −0.00083 / 0.0766 | not end-on | not end-on | not end-on |
| 3 mm row | not read | 0.49700022 m | 0 m/s | 0 rad/s |

Every end-on drop's highest centre over the run is 0.4998 m, against Touching + 12.3 mm.

- **Gates.**
  - The WIP commit's hook ran its scoped 151 tests: 0 failed, Skipped 0.
  - **Full round 30** (`full-round-30.log`) ran on WIP `e8b0bb2e`. That is the final tree except for this Gates text and the spec's Verification line, so no test or production file differs from the candidate.
    - WorkerAotGuard.Tests 0/17/0/17, Coverage.Tests 0/131/0/131, BundleElements.Tests 0/332/0/332, E2eRunner.Tests 0/374/0/374, CuriousContraptions.tests 0/8340/0/8340 (failed/passed/skipped/total).
    - Builds: 0 warnings, 0 errors.
  - Maintainability: not run, because no production code changed.
  - `git diff --check 9b8b9183`: clean.
  - Cost: not re-timed, because only tests and records changed.

## E26 — review pass 14 of `cdc1f342`, the owner's final narrow repair

**Owner decision.** This is the final narrow repair of `cdc1f342`. After it, only Verification Gap and Forward-Only re-check the candidate, followed by SnapshotApproval and the push. Any later test-design finding in `ThinWallHollowContactTests` goes to the test-quality-cleanup slice.

- Forward-Only and Element-Free: clean.
- Blind Hunter, Edge Case and Verification Gap found F1 to F5.
- Tests and records only, with no production change.
- Readings come from `p14-scoped-1.log`: 27 of 27 passed on the first run, so the STOP conditions did not trigger.

- **F1, sideways drift.**
  - Pass 13's claim that a tube sliding off the end "drops past it" was false: equal-radius annuli keep supporting the tube out to about 44 to 62 mm off the axis.
  - `AssertNoDrift` holds the run's largest lateral offset from the lower tube's axis, less the start's offset and measured in the lower tube's frame, to 1/128 m (7.8 mm), §7 Island Energy's transient displacement. It applies on the end-on drops and on the 3 mm row's upper tube.
  - Defect: a radial push-out normal at the rim walking the tube sideways in steps under the 4.52 mm travel bound, tens of mm up to the unsupported range of about 44 mm. The bound lies inside half of that.
  - The "no lateral bound" claims in the test and the Annex are corrected.
- **F2, unpaid energy.** The check is now `gain = max_t(E(t) − min_{s≤t} E(s))`, measured from the admitted state, against `Σ_b ½·Launch(g_lim,b)²`, with `Launch(g) = min(g·0.05 s, √(2g·(1/64) m))` and `g_lim = max(−g, 1 m/s²)`.
  - The bound is 0.1203 J for one gravity-declaring part, 0.1215 J with a floating lower tube and 0.2406 J standing.
  - Launch bounds unpaid speed at any time, so a run-wide check is right. This is not the floor-only 0.05 m/s form of passes 10 and 11.
  - Defect: a part kicked from rest at the slowest drop's 1 m/s, 0.5 J/kg over its lowest. The bound lies inside half of that, with 0.24 J standing just inside 0.25 J.
  - A correct recovery restoring a t/2 sink gains about 0.019 J.
  - The note states that an elastic rebound within one tick is not seen.
- **F3, the rebound citation.** The test note cites:
  - the shared restitution target path, `SubstepPasses.cs:145` (`TargetPostBounce = Restitution · Approach`), with the pair's restitution at `WorkshopConstraintSolver.cs:66`. Restitution 0 gives a zero target whatever the normal, and this slice changes neither file;
  - `ZeroRestitutionPackageControlDoesNotReturnImpactEnergy`;
  - `TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy` for hollow–hollow pairs.
- **F4.** The "gone again by 1 s" comment now reads the rest window, the last 0.5 s (ticks 61 to 120).
- **F5.** The spin note's defect value: the kept 0.15 m/s push at the 0.56 m rim is 0.27 rad/s.
- **Records.**
  - Change Log 18 and the Pass 13 triage moved verbatim into Archives A and B.
  - The spec adds Change Log 19 and the Pass 14 triage, which records the owner decision.
  - Every acceptance row cites full round 31 (this entry).

Readings (energy gain over the lowest so far against its bound; the largest sideways drift over the run, against 7.8 mm on the end-on rows):

| Row | Energy gain / bound (J) | Sideways drift |
| --- | --- | --- |
| CoaxialOntoStatic | 0 / 0.1203 | 0.000 mm |
| CoaxialOntoDynamic | 0 / 0.1215 | 0.000 mm |
| CoaxialOntoStanding | 0 / 0.2406 | 0.000 mm |
| RimOffsetFastOntoStatic | 0 / 0.1203 | 0.000 mm |
| RimOffsetSlowOntoStatic | 0 / 0.1203 | 0.000 mm |
| FrustumCoaxialOntoStatic | 0 / 0.1203 | 0.000 mm |
| FastCoaxialHeadOn | 0 / 0.1215 | 0.000 mm |
| TiltedSpinningOntoStatic | 0 / 0.1203 | not asserted (not an end-on landing; read 1197 mm) |
| TiltedSpinningOntoDynamic | 0 / 0.1215 | not asserted |
| TiltedSpinningOntoStanding | 0 / 0.2406 | not asserted |
| SidewaysSpinningOntoEnd | 0 / 0.1203 | not asserted |
| FrustumTiltedSpinningOntoStatic | 0 / 0.1203 | not asserted |
| 3 mm row | not read | 0.000 mm |

The rest-window maxima are unchanged from E25.

- **Gates.**
  - `git diff --check`: clean.
  - Scoped: `p14-scoped-1.log`, 27 of 27.
  - WIP `373796bc` through the hook: 151 of 151, Skipped 0.
  - Full round 31 (`full-round-31.log`, on `373796bc`'s sources, exit 0), failed/passed/skipped/total:
    - WorkerAotGuard.Tests 0/17/0/17;
    - Coverage.Tests 0/131/0/131;
    - BundleElements.Tests 0/332/0/332;
    - E2eRunner.Tests 0/374/0/374;
    - CuriousContraptions.tests 0/8340/0/8340;
    - builds 0 warnings and 0 errors.
  - Maintainability and cost: not run, per the brief.

## E27 — publication receipt, 15 December 2026

Records only, so no full round ran; the normal pre-commit hook ran on this receipt commit.

- **Pass-15 re-check of `fcb52bda`** (owner decision: final narrow repair, Verification Gap and Forward-Only only):
  - Forward-Only: no violation.
  - Verification Gap: F1 to F5 closed, with no new behavioural defect, no gameplay defect and nothing blocking. Its seven test-design items for `ThinWallHollowContactTests` went to [`test-quality-cleanup`](../deferred-work.md#test-quality-cleanup) by the owner's decision of 15 December 2026.
- **SnapshotApproval: Pass on `fcb52bda`** (`fcb52bdad108f9f65faed319494afd88ca78fcf4`), from an independent reviewer, on all nine criteria:
  1. one parent, `9b8b9183`, so a fast-forward;
  2. full round 31 green, tied to WIP `373796bc` by timestamps and code-identical to the candidate;
  3. hook `p14-hook3` at 151/151 with Skipped 0, its snapshot matching the candidate's exact `.cs` set;
  4. `git diff --check` clean;
  5. no skips or hashes;
  6. the review record present;
  7. maintainability p9 still applies, since there is no production change since `38766dc1`;
  8. scope all in-slice;
  9. nothing under `.tools/` committed.
- **Pushed** `9b8b9183..fcb52bda` to `origin` `main` on 15 December 2026; `git ls-remote` returned `fcb52bdad108f9f65faed319494afd88ca78fcf4`.
- **Unverified:** remote CI, the Pages artifact and deployment (owner instruction of 29 October). Browser qualification stays pending until the post-catalogue E2E phase.
- **Next:** `test-quality-cleanup`.

<a id="archive-a-spec-change-log-1-to-13"></a>
## Archive A — Spec Change Log 1 to 19

Moved verbatim from `spec-initial-overlap-refusal.md` for the close budget: entries 1 to 13 at review pass 9, entries 14 to 18 at review passes 10 to 14, and entry 19 at the publication receipt; the spec keeps a one-line summary of each entry. The archives are history only and carry no requirement: the rulings still in force are restated in the spec's "Rulings in force". References in these entries to "this slice", "R" rows and acceptance rows are to the spec.

1. 13 December 2026, implementation owner, before any fixture was corrected (run log E3): the planned check added a second overlap rule beside the compiler's delivered `ValidateHollowPlacement` (hollow pairs, `WorkshopEditRejection.InitialOverlap`, own-root exemption). Amended: one rule at admission, the compiler guard deleted, the refusal reaching the editor as `InitialOverlap` (R5). The exemption follows Hollow SDF §1's sentence, "constrained mechanism children retain their declared own-parent contacts": a child's own parent is the body its declared joint constrains it to, and its package root by the declared `Owner`, so both pairs are exempt (R3); the C2i rotors are neither joined nor owned by each other and stay measured. The delivered fixtures confirm the reading (a hinge supported by another hinge, and a prismatic's moving support with its head, run log E4). The `MachineWorld` filter changed from converting the refusal to `InvalidConstruction` to keeping the phase on a declared edit refusal. KEEP: compile-side placement (R1), the narrowphase and hollow guard as the one measure.
2. 13 December 2026, coordinator rulings on the first candidate's three follow-ups, all fixed in this slice (run log E7). Ruling 45: the refusal stays `WorkshopEditRejection.InitialOverlap` with `AdmissionRefusal.InitialInterpenetration` as its cause, and Hollow SDF §1 names it (R5). Coincident centres: two balls on one point are interpenetration beyond tolerance, so admitting them and never separating them failed A1 and play; `CollideSphereSphere` gives them world +Y at the full depth (a numerical recovery inside the same rule), and A1 gains a coincident row for every solid pair, A4 (b) the runtime separation. Moving-pair recovery: the deleted dynamic-support rows return as A4 (a), from a committed overlap. KEEP: everything in Spec Change Log 1.
3. 13 December 2026, implementation owner, before the second handoff (run log E8): ruling 3 asks for the moving-pair overlap to arise by motion. A heavy box dropped on a ball resting on a floor reached only s_slop (0.2 mm) up to 1000:1 mass ratio, but a spinning arm striking a ball reaches 2 to 4.5 mm, because contacts are speculative along the linear closing distance only; that strike is now A4 (a), and the committed-depth case is kept as A4 (c) for the cap per tick, which the strike cannot isolate. A1 gains the off-centre sphere-on-axis row. KEEP: Spec Change Log 2.
4. 14 December 2026, coordinator, review pass 1 of `91ce0bc4` (run log E9). Ruling 46 narrows R3 to exactly the pairs the engine never collides and a child against its own root joined to it by a declared revolute or prismatic; the plain owner exemption and the exemption of every jointed pair with collision enabled are deleted, and A1's rows follow. The by-motion half of ruling 3 is withdrawn: the spinning-arm strike test is deleted, its 2 to 4.5 mm measurement kept in run log E8 as evidence that a committed overlap is a reachable state, and every moving-pair recovery test starts from an overlap written into the committed world after admission (`LawWorld.Place`). D1 and D2's deleted rows are restored that way, and A1 gains dynamic hollow rows. The coincident sphere normal is oriented so a dynamic body rises out of a static one (A4 (c)); the two-dynamic row no longer asserts a direction. The new recovery tests' tolerances are set from their predicted defects (24ag). The refusal names its two colliders, the header returns to Build Mode after a refused edit, and `ICoreGeometry.IsHollow` is deleted. A3 corrects its Planned-lessons claim. KEEP: Spec Change Logs 1 to 3 except where this entry replaces them.
5. 14 December 2026, owner decision 24ak and the coordinator's rulings on the pass-1 deviations (run log E10). The gas-envelope placement check is deleted: one overlap rule remains, and an envelope prepared into a static solid is admitted and pushed clear at Run start (A5). The player's refusal text carries no ids; `Detail` keeps them for diagnostics. The BallDetector step change and the static-sphere row's 0.5 mm upper bound are accepted. KEEP: Spec Change Log 4.
6. 14 December 2026, coordinator, review pass 2 of `3c5d0ff6` (run log E11). Ruling 46a: the jointed exemption covers the two bodies of a declared joint within one part (both resolve to one `Owner` root), so a chained hinge whose support is another hinge body is admitted, and a child joined only to a sibling and lying in its root is refused (R3; Hollow SDF §1 says what a child's own parent is). Ruling 47: the placement composer's grid-pose hollow-wall refusal is deleted, so Construct refuses that overlap once. Members with no production caller are deleted (`ICoreGeometry.MaterialSupport`, `ICoreGeometry.CreateMaterialQueryWorkspace`, `IMaterialQueryWorkspace`, `CompiledIdentityMap.IsChild`). Every rounding-scale bound this slice added, restored or rewrote now comes from a named defect, and the 0.5 mm band is named the seat band (s_slop is 0.2 mm). A4 (c) runs in both declaration orders from an authored start; A5 gains its refusal control. KEEP: Spec Change Logs 4 and 5 except where this entry replaces them.
7. 14 December 2026, owner decision 24al and the coordinator's ruling on the blocked hand-back (run log E14). A hollow pair keeps a contact at every depth by one rule. `CollideHollow` solves every candidate, the surface witnesses included, and `Overlaps` counts the same set. `SurfaceWitnesses` refines each grid minimum in both coordinate orders, two passes each (the old four passes split, so the cost is unchanged: 171.47 against 177.72 ms per tick), and keeps the deeper: a deep minimum lies on the other solid's medial crease, and the old u-first descent stopped short there, so the overlap stalled at 8 mm. A witness's normal is the direction in the target's incident cone best aligned with the source's reversed cone, and a witness whose best alignment is not positive (co-oriented ends) is no contact. Hollow SDF §3 states the rule. Rejected: rim-circle witnesses (the deep point lies on the wall above coplanar ends, while the rim stays within 0.14 mm); a central-difference normal (at a crease it is the wall/end bisector, about 50° into the ends); and exact cone membership (descent leaves a grazing witness up to about 1 mm off the symmetric azimuth, about 1e-3 rad off the cone). The penetrated rows' observable is `SurfaceGap`, an oracle independent of the contact query. A resting row covers stacked and side-by-side hollow parts. KEEP: Spec Change Log 6.
8. 14 December 2026, coordinator, review pass 4 of `0fc01dcc` (run log E15). Attempt 3 tied `Overlaps` to the witness normal's filter, so admission admitted two identical dynamic tubes 1 mm apart and two coaxial tubes telescoped along their axis, which `f8aba3b9` refused. One witness search now serves two readings (Hollow SDF §3, under Scene Graph §1's admission rule): admission and the placement composer read the smallest gap over every candidate and every hollow-pair surface witness, whatever its normal; the runtime receives a witness as a contact only when its normal opposes the other surface. This also closes the margin-0 supporting-pair mismatch. Candidates merge by point alone. A1 gains the telescoped, 1 mm, sleeve and clear side-by-side rows; `IdenticalHollowSolidsDoNotInventOpposingSurfaceNormals` asserts the 1 mm depth is found (so it cannot pass with zero candidates) and that no contact pushes sideways. `AdmissionRefusedException.Detail` and its overload are deleted; the refusal carries its typed reason only. The deep-frustum test folds into the momentum theory's 10 mm end bound; its energy bound is deleted; the resting test becomes the friction-0 frustum slide and a ring resting on a tube end. Measured, no kernel change (item B): two thin-walled coaxial tubes pressed more than one wall (3.9 mm) into each other end on end have no contact (run log E15); the coordinator takes that to the owner. KEEP: Spec Change Log 7, except where this entry replaces its depth sentence.
9. 14 December 2026, owner decision 24am and coordinator ruling 48 (run log E16). The owner chose a new contact kernel in this slice for thin-walled moving hollow pairs, over a 10 mm wall floor or a known limit. Three rules were delivered:
   - **The rise bound (ruling 48).** A Push face minimiser that breaks a bound derived from its own row targets ends by the existing stop rule (N_stop = 2 projected sweeps). It is a fourth trigger of the one stop rule, beside the work cap, a stall and the energy certificate, and not a clamp or a new path. Why: the push cap bounds row targets, not the face minimiser, and E = ½Σλt cannot see a launch. Rejected: a rank-tolerance change, which would shift every solve's basis; and a fix in hollow contact generation only, because antiparallel rows with disagreeing targets are element-free.
   - **The far-face rule.** A supporting pair takes no feature deeper than the target's own distance at the witness, beyond the contact allowance, because that is the wall's far face.
   - **Unreduced hollow manifolds.** A hollow pair's manifold keeps every candidate.

   The tunnelling control found the defect hollow-specific: solids hold. Acceptance: `ThinWallHollowContactTests` (nine admitted drops, with an independent mid-wall crossing oracle; three crossed on `ac57412d`) and the rise-bound fixture with its series-chain control. Placed overlaps are excluded as acceptance for this item. Cost: 182.93 ms against the 195.49 ms cap.
10. 14 December 2026, coordinator, review pass 5 of `613bf23f` (run log E17). Narrowed by deletion first, decided by measurement. This continues attempt 4.
   - **Step 0, no-fling assertions.** Every thin-wall drop now also bounds per-tick displacement beyond committed speed (under half the 17.6 mm fling) and unpaid speed (under §7 Launch, 0.49 m/s, read from energy gain so a spinning part's paid rise is not counted); the end-on rows also end within t/2 above Touching and at rest. Two rows stand the lower tube on the bench under gravity (coaxial and tilted), so the island carries the bench's rows. Re-read on `ac57412d` with the final oracle, four of E16's nine rows crossed, not Change Log 9's three, and both new standing rows crossed: E16's parent table predates the oracle's rim band narrowing from 5 mm to t/2 in round 17, which samples the wall nearer its ends (run log E17).
   - **Step 1, rise bound deleted (coordinator ruling 48a withdraws ruling 48).** With the trigger, `ExactSolveEnd.RiseStop`, its counters and diagnostics, the `hollow-coaxial-push-rise.view` fixture, both `StoppedSolveTests` rows and the Annex trigger text deleted, all eleven drops held: no crossing, at most 1.39 mm per tick beyond committed speed, no energy gain. The Rows files are back to main's text. The Annex records the Push face's limit and names `ENGINE-TUNNEL-QUALIFICATION` as its owner; the Push-Out Speed row states it.
   - **Step 2, manifold (coordinator ruling 49).** Main's reduction restored for every partner, with the far-face rule kept: four drops crossed (tilted onto static, floating and standing tubes at ticks 6, 4 and 4; sideways at 10). So a manifold between two hollow colliders keeps every candidate, and a hollow collider's manifold against a plane, box or cylinder is reduced as on main. The property reason is stated in Physics Core §5.2 item 3 and Hollow SDF §3 (reason withdrawn in Change Log 11 / P6-6).
   - **Step 3, coverage.** The kinetic-energy bound, spin included, returns on the nine clear momentum rows; the penetrated rows' end bound goes from 10 to 4 mm; side-by-side rest rows (a tube and a frustum 0.1 mm beside a standing tube, §7 Creep over 5 s); `AFrustumSlidesLevelAndARingRestsOnATubeEnd` split into `AFrustumSlidesLevelAcrossATubeEnd` and `ARingRestsOnAStandingTubeEnd`; A1 straddle rows (side by side 0.12 mm in refused, 0.08 mm admitted) and a corrected summary for the 2.0001 m row; a query-level far-face row; and a 50 m/s head-on thin-wall row, the highest closing speed one energy source plus a fall through the bench volume gives in Workshop content, a heavier part passing a lighter one more in a collision not counted (each part 25 m/s: the springboard's ½ · 1200 N/m · (0.2 m)² = 24 J into the 0.15 kg baseball is 17.9 m/s, above the cannon's 12 m/s target, then a fall through the bench volume's 9.46 m under the 16 m/s² combined field bound). It holds. Hollow pairs above 50 m/s join `ENGINE-TUNNEL-QUALIFICATION`'s contract and `deferred-work.md`.
   - **Step 4, records.** Owner decision 24al's text now separates the owner's choice (fix in this slice) from the coordinator's ruling on how, and states what was measured in place of "every depth a Run can reach"; Hollow SDF §3 records the hollow–hollow limits with their owner.
   Cost: 182.74 ms per tick against the 195.49 ms cap.
11. 14 December 2026, coordinator, review pass 6 of `cf22de36` (run log E18). Tests and records only; production code changed in one comment.
   - **Fling checks without an entry-speed allowance (P6-1).** Pass 5's per-tick check allowed the faster end speed over the tick, 36.7 mm on a 4.4 m/s landing tick and 208 mm at 25 m/s, so a 17.6 mm fling on the impact tick passed. Each moving part, the floating lower tube included, now reads how far its displacement lies off the travel its entry and exit velocities carry: the triangle from no move to a whole tick at either. Free flight's substeps land on its far edge, so a Push displacement reads in full in every direction. The bound is 8.8 mm. The brief's two mechanisms were tried first and set aside, for different reasons:
     - Post-contact speed alone read the travel before contact as fling: 8.7 mm against 8.8 mm on a tick with no fling.
     - Entry segment plus exit speed in any direction left a fast leaving tick blind, with about 28 mm allowance on the sideways row's tick 9.
   Travel within the triangle, toward the partner included, is left to the crossing oracle and the end-on depth bound. The end-on rows also bound the axial separation at Touching + 8.8 mm on every tick. Every row holds: at most 1.44 mm, and 0 mm above Touching. On `ac57412d` the three end-on drops read 9.0, 21.5 and 39.4 mm, and two stood 23.5 and 37.8 mm above the end. That kernel's tilted and sideways rows read 1.0 to 2.3 mm, because they crossed instead, so no fling off end has been shown to this check. The Annex cites both checks.
   - **Rebound and energy checks restated (P6-2).** Push velocities are discarded, so neither check sees the fling. `rising` is replaced on the end-on rows by the axial separating speed against §7 Launch, whose defect is a committed rebound off a restitution-0 contact (the slowest drop's 1 m/s back). The energy gain is read over the lowest energy so far, so an impact's loss cannot hide a later gain, and its defect is committed energy creation (a part relaunched from rest at 1 m/s). A rebound keeps energy and an energy gain can come with spin, so each check has a defect the other cannot see.
   - **Turn measure (P6-3).** `APartStandingBesideATubeStaysAtRest` reads the turn as 2·asin of the relative rotation's vector part.
   - **Query-level far-face row deleted (P6-4).** `CoaxialThinTubeEndsGiveNoOpposedContactsAtOneWitness` called `HollowContactQuery.Measure`, which is not a defined interface. The drop Runs cover the outcome: the fling checks read 9.0 to 39.4 mm on the kernel without the rule, and the crossing oracle catches its other rows. The end-on rows resting within t/2 of Touching cover its 1 mm positive case.
   - **Solid partner across a bore (P6-6).** `ASolidPartDrivenIntoAThinTubesInnerWallStaysInsideIt` (originally `ASolidPartAcrossAThinTubesBoreStaysInsideBothWalls`, its sliding rows deleted in Change Log 12 / P7-6): a box and a cylinder (radius 1/16 m) lie across a thin tube's bore, their outermost points 0.1 mm inside, and are driven at 4.4 m/s into one inner wall. Neither reaches past the mid-wall: box 0.57 mm and cylinder 0.20 mm against 1.95 mm. The rows show the inner-wall narrowphase holds a solid against a thin bore wall; they do not tell the reduction apart, which always keeps one point at each end. Ruling 49's reason, non-convexity, is withdrawn, because a convex partner in a bore also has opposed normals in two regions; a solid pressed into two opposed loaded regions at once is unproven, owned by ENGINE-TUNNEL-QUALIFICATION. Physics Core §5.2 item 3, Hollow SDF §3, R7 and the `CollideHollow` comment now state the split as measured. §5.2 item 3 also states the sphere exemption (P6-9).
   - **Records (P6-7, P6-8, P6-11, P6-12).** The end-on rest claim is now the asserted t/2, with 0.2 mm recorded as measured. "No admitted scene produces" becomes "not observed in the measured thin-wall hollow drops", with general proof owned by `ENGINE-TUNNEL-QUALIFICATION`. The clear-row energy bound now names its own defect, a momentum-keeping super-elastic exchange (0.3125 J; bound 0.21875 J). The coincident-hollow precondition is now a property of declared geometry: a `Dynamic` body that declares a Tube, Frustum or Torus collider also declares a solid collider of the same body enclosing part of it deeper than the 0.1 mm placement tolerance. The earlier "solid on the same pose" was false for the weight's three tori, and the linear pusher's slider head was missing from the list (bundle scan, run log E18).
12. 14 December 2026, coordinator, review pass 7 of `d18418bf` (run log E19). Tests and records only; production code changed in one comment.
   - **Far-face rule at its depth (P7-1).** `ACoaxialThinTubeWrittenThreeMillimetresIntoAnotherIsNotFlung`: the coaxial thin-tube pair, admitted clear and written 3 mm end on into each other (`LawWorld.Place`), stepped 1 s. It asserts the travel and turn checks, an axial separating speed under §7 Launch and the end-on rows' height bound (the upper centre never above Touching + 8.8 mm), not depth or crossing (no contact at that depth is the end-on limit `ENGINE-TUNNEL-QUALIFICATION` owns). This kernel: 0 mm off travel, 0 mm rim turn, separating 0 m/s, highest centre 0.497 m (3 mm below Touching throughout). On `ac57412d`, which had neither thin-wall rule: 3.7 mm off travel, an 18.2 mm rim turn and 24.3 mm above Touching, so the turn and height checks fail it. No fling on this kernel, so the STOP condition is not met.
   - **Angular fling check (P7-2).** Each moving part's per-tick rotation beyond max(|ω_entry|, |ω_exit|)·T, times its rim radius √(0.5² + 0.25²) m, stays under half the 17.6 mm fling, on the drop rows and the 3 mm row. This kernel: at most 0.058 mm (TiltedSpinningOntoDynamic). On `ac57412d`: CoaxialOntoStatic, CoaxialOntoDynamic, CoaxialOntoStanding and FastCoaxialHeadOn read 5.7 to 19.9 mm, two of them above the bound.
   - **Energy check's own defect (P7-3).** The momentum test's clear-row bound is now 0.140 J, half-way to the 0.155 J of an equal-and-opposite kick that opens no normal gap (the exchange impulse applied along a witness normal turned 75°); the super-elastic defect is the opening check's. D1 states it.
   - **Triangle as an approximation (P7-4).** The travel check's comment states the triangle approximates committed travel and argues its margin: a mid-tick excursion would have to move a part 8.8 mm within three substeps and be undone in the same tick.
   - **Bore row (P7-5, P7-6).** The sliding control rows are deleted: the reduction keeps the deepest point and then the farthest, so with two end regions both are always kept and the rows tell no reduction defect apart. The driven rows, renamed `ASolidPartDrivenIntoAThinTubesInnerWallStaysInsideIt`, show the inner-wall narrowphase holds a solid against a thin bore wall, and assert that the part was observed on more than half the ticks (120 of 120). The kernel comment, §5.2 item 3, Hollow SDF §3 and R7 now say what is known: hollow–hollow pairs stay unreduced because four drops crossed with the reduction; plane, box and cylinder partners keep main's reduction with no measured scene showing it drop a loaded region; a solid partner pressed into two opposed loaded regions of a 1/256 m hollow collider is unproven. That scenario joins `ENGINE-TUNNEL-QUALIFICATION`'s contract, the `hollow-pair-tunnel-scope` entry and engine-design-gap item 17.
   - **Coincident-hollow guard (P7-7).** `CatalogueIntegrationTests.GuardEveryMovingHollowColliderIsEnclosedByASolidColliderOfItsBody` reads the committed `elements.bundle.json`: for every Dynamic body (a base body whose kinematic mode is Dynamic, and every slider and hinge body), each Tube, Frustum or Torus collider has a solid collider of the same body that admission's overlap measure finds deeper than `HollowContactQuery.PlacementSlop`, at every corner of the collider-binding parameter ranges; it fails naming the part, body and corner. It passes, and its positive control, the ball with its sphere removed, is named as unenclosed. Existing guards' naming puts `Guard` first, so the name does. Hollow SDF §3 and the epics contract cite it; the weights' hook-ring measurement is cited as run-log evidence (E18).
   - **Records (P7-8, P7-9, P7-10).** The sphere exemption is attributed to behaviour before the slice. The Annex says `ac57412d` lacked both thin-wall rules and cites the 3 mm row for the far-face rule; the Push-Out Speed row and `deferred-work.md` say "with the two thin-wall rules". Change Log 10 step 2 and pass-5 triage row 2 are annotated as withdrawn; P6-12's depth is stated at the default mass. `deferred-work.md` gains the solver-load entry (P6-5) and the admission raw-quaternion entry (Forward-Only item 5; withdrawn in Change Log 13 / P8-1).
13. 14 December 2026, coordinator, review pass 8 of `0f2b719c` (run log E20). Tests and records, and one production refactor: admission's collider posing moved into a shared function, unchanged.
   - **Raw-quaternion deferral withdrawn (P8-1).** `RefreshCollider` applies the same zero-vector-part rule on both paths and both copy body quaternions raw, so admission and the engine agree; the `deferred-work.md` entry is deleted and triage row P7-10b rejected.
   - **Side-on exchange direction (P8-2).** The momentum test's clear rows assert B's speed off the line of centres under 0.0625 m/s, half the 0.125 m/s a witness normal turned 30° gives: across the line in every row, vertically only where both walls are symmetric about mid-height (tube, full-sweep torus). Measured: at most 3.1·10⁻⁷ m/s across and 3.6·10⁻¹⁶ m/s vertical. D1 states that turns from 60° to about 67.7° create energy under the allowance, which the energy check cannot see and the off-line check reads.
   - **Guard controls and coverage (P8-3).** The guard names a collider by its index in the body's baked list, so a disabled collider no longer renumbers the rest; asserts that the bodies it measured are exactly the Dynamic bodies whose baked lists declare an enabled hollow collider, read from the lists themselves; and carries four positive controls, one per scope it claims: the ball without its sphere; the ball with its sphere shrunk to 0.30 m, short of the seam torus at 0.322 m; the linear pusher's slider body with its sphere shrunk to 0.20 m (body 1, collider 2); and the weight's lower hook ring rebound to 0.12 m per kg + 0.06 m, inside the cylinder at 0.25 kg and above it at 8 kg, named only at mass = 8.
   - **Gravity-free launch (P8-4).** The 3 mm row and the drops onto a floating tube bound the axial separating speed at §7 Launch's 1 m/s² floor, 0.05 m/s, inside half a committed recovery push at v_push, 0.15 m/s. Measured: 0 and 7.6·10⁻¹⁹ m/s; on `ac57412d` the floating rows read 0.055 and 0.061 m/s.
   - **Bore theory control (P8-5).** Its note records why it has no inline control (testing guidance rule 5): the positive row reads the defect itself, and the one-cause control (the part not driven into the wall) catches nothing it misses.
   - **Fling bounds from their own defect readings (P8-7).** Travel 4.52 mm, rim turn 2.87 mm and rise above the end 1.6 mm, each half the smallest reading of that quantity on `ac57412d` in a scene the assertion catches (9.04, 5.74 and 3.20 mm); each failure note states its own predicted values. Travel does not tell the 3 mm row apart (3.7 mm there), so its turn and rise carry it; the tilted and sideways rows are the crossing check's. This kernel reads at most 1.44 mm, 0.058 mm and −0.2 mm.
   - **Shared posing (P8-8).** `InitialOverlapAdmission.Pose` poses one collider on a body as admission measures it. Admission's loop and the guard both call it, and the guard's copy is deleted.
   - **Records (P8-6).** The acceptance cases list the guard under architecture guards; Change Log 11's bore bullet names the renamed test and the narrowed claim.
14. 14 December 2026, coordinator, review pass 9 of `120a7de6` (run log E21). Tests and records, and one production refactor: the compiler's collider declaration moved into a shared function, unchanged. (Moved here verbatim at review pass 10; its P9-5 rise bound was replaced by the per-body rule in Change Log 15, run log E22.)
   - **Frustum vertical (P9-1).** B's vertical speed is asserted in every clear row of the momentum test, under 0.087 m/s where a frustum takes part: half-way from the 0.049 m/s of its 11.3° taper to the 0.125 m/s of a 30° turn. Largest reading 0.0468 m/s (Frustum/Torus); every row logs it.
   - **Shared declaration (P9-2).** `WorkshopPhysicsCompiler.Declare` declares one baked collider on a body; `AddGeometry` and the guard call it, and the guard's restated constructor is deleted.
   - **Guard summary (P9-3).** Slider and hinge bodies share one enumeration, which the declaring-equals-measured equality covers; the slider control exercises it.
   - **Annex (P9-4).** "Limit of the Push face" states the current travel, turn, rise and floor-launch bounds with their sources.
   - **Rise from §7 (P9-5).** The end-on rise bound is §7 Launch's rise at the scene's limit gravity: 12.3 mm, and 1.25 mm at the 1 m/s² floor where a tube is gravity-free. It catches the 23.5, 23.6, 24.3 and 37.8 mm readings on `ac57412d`; the 3.2 mm static reading is the crossing check's (and travel's and turn's). Both height checks stay, each with a defect the other misses.
   - **Close budget (P9-6).** Change Log entries 1 to 13 and triage passes 1 to 8 moved verbatim to the run log.
15. 14 December 2026, coordinator, review pass 10 of `28b207c7` (run log E22). Tests and records only. (Its Launch, hold and energy checks were deleted in entry 16, review pass 11.)
   - **§7 Launch per body (P10-1).** Each moving tube is held by its own declared gravity (§3.1's limit gravity is a body's). Declaring at least 1 m/s², it leaves under 0.49 m/s and the upper centre stays within 12.3 mm above the end. Gravity-free, it leaves under 0.05 m/s and moves under 5 mm off the end within any 0.1 s hold, read from release. The energy check takes the lowest such speed of the moving parts. The scene-wide selectors and the 1.25 mm bound are deleted; the Annex follows.
   - **Computed taper (P10-2).** The frustum's vertical bound is computed from its unit lanes: 0.0870 m/s.
   - **Records (P10-3, P10-4).** The Architecture-guards line states the shared slider and hinge enumeration. The archives are history only, and the rulings still in force are restated above.
16. 15 December 2026, coordinator, review pass 11 of `4bd556a6` (run log E23). Tests and records only. The launch, rise, hold, separating-speed and energy-gain checks are deleted; every recorded fling is still caught by the crossing, travel, turn and rest checks. The 3 mm row gains the 1 s rest check on its upper tube. The Annex is restated, and the taper uses the absolute radius difference. (The whole-run rise bound and an energy envelope returned in entry 17, review pass 12.)
17. 15 December 2026, coordinator, review pass 12 of `0031be28` (run log E24). Tests and records only. The end-on drops' whole-run rise bound (12.3 mm, §7 Launch) and one energy envelope on every drop (§7 Island Energy's transient allowance) return. The rest check also bounds lateral creep and relative spin. The Annex is corrected, and every acceptance row cites round 29. (Entry 18, review pass 13, deleted the lateral bound, took rest over the last 0.5 s and gave every moving part its limit gravity in the energy allowance.)
18. 15 December 2026, coordinator, review pass 13 of `8f5f7828` (run log E25). Tests and records only:
   - energy creation, with each part allowed its limit gravity;
   - rest over the last 0.5 s, with §5.3 spin;
   - the lateral bound deleted;
   - rebound coverage recorded;
   - the Annex;
   - round 30.

   (Entry 19, review pass 14, restored a 7.8 mm drift bound and re-based the energy check on §7 Launch's unpaid speed.)
19. 15 December 2026, coordinator, review pass 14 of `cdc1f342` (E26), the owner's final narrow repair:
   - the 7.8 mm drift bound;
   - unpaid energy under §7 Launch;
   - the restitution path cited;
   - round 31.

<a id="archive-b-review-triage-log-passes-1-to-8"></a>
## Archive B — Review Triage Log, passes 1 to 14

Moved verbatim from `spec-initial-overlap-refusal.md` at review passes 9 to 14 and the publication receipt for the close budget; the spec keeps a one-line summary of each pass. History only: these rows carry no requirement. "Change Log" and "run log" references are to Archive A and the entries above.

Pass 1, candidate `91ce0bc4` (coordinator's findings message, 14 December 2026). Route `patch` = fixed in this candidate by the implementation owner; `record` = recorded, no change.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| 0 | Forward-Only | `ValidatePreparedGasPlacement` in `WorkshopPhysicsCompiler.GasPlacement.cs` may be a second overlap rule | Owner decision 24ak (14 December 2026): deleted with its call and file; `InitialOverlap` keeps one producer; an envelope prepared into a static solid is admitted and pushed clear at Run start, asserted by `BalloonTests.AVacuumEnvelopePreparedIntoAWallIsAdmittedAndPushedClearWithoutBeingFlung`; CAT-003 row 8 and EL-125 row 6 amended | patch |
| 1 | Element-Free F1; Verification Gap 4 | The exemption covered every owned child and every jointed pair, wider than the engine's collision filter and Hollow SDF §1 | Ruling 46: exempt exactly the pairs the engine never collides, plus a child against its own root joined to it by a declared revolute or prismatic (R3); A1 rows: unjoined child refused, jointed child admitted, connected prismatic and revolute refused, disabled prismatic and revolute admitted; enum doc, class summary and R3 state the one rule | patch |
| 2 | Edge Case 1; Blind 2 | The coincident normal is world +Y whatever the pair, so a static first sphere pushes its dynamic partner down; the two-dynamic test asserted world +Y | Oriented so a dynamic body rises out of a static one; A4 (c) asserts the ball ends above the static sphere; A4 (a) asserts separation and the seat only | patch |
| 3 | Verification Gap 3 | The spinning-arm strike test does not isolate the behaviour it claims | Deleted; its measurement kept in run log E8; the by-motion half of ruling 3 withdrawn (Spec Change Log 4) | patch |
| 4 | Blind 1; Verification Gap 1–2; Element-Free F3 | Deleted rows (D1, D2) were still reachable coverage | Restored with `LawWorld.Place` after admission: three penetrated hollow rows, the dynamic-support cadence rows, the tilted cylinder's 1 mm start with a mm-scale band; A1 adds dynamic hollow rows at 1.9998 and 2.02 m and a dynamic hollow against a dynamic ball | patch |
| 5 | Blind 3 | The new recovery tests used a 1 µm every-tick monotonic check and 23 µm drift bounds (rounding, not defects) | Monotonic check dropped; drift bounds 1 mm (under half the 3.4 mm one-sided-push and 4 mm wrong-normal defects); per-tick cap at 1.5·v_push·T (halfway to the 2·v_push·T defect) | patch |
| 6a | Edge Case 2 | After a refused edit the header stays "CHECKING PLACEMENT" | `ui/WorkshopGpu.cs` returns it to "BUILD MODE"; A2 asserts it | patch |
| 6b | Element-Free F4 | No test asserted the typed cause | `HollowElementTests`' refused row asserts the inner `AdmissionRefusedException` with `InitialInterpenetration` | patch |
| 6c | — | `ICoreGeometry.IsHollow` left without callers | Deleted with its implementation | patch |
| 6d | — | `BallDetectorTests` supplied ball B at -1.0 m while it is authored at -2.0 m | `pBInit` -2.0 m; step 1 moves it to -1.0 m (the fixture's 64 m/s speed domain; deviation accepted by the coordinator, 14 December 2026); comments match the values | patch |
| 6e | Edge Case 3 | The refusal did not say which parts overlap | `AdmissionRefusedException.Detail` names the two colliders, shapes and bodies for diagnostics. Coordinator ruling (14 December 2026): no raw ids in the player's text. Mapping bodies to part instances would need structured ids on the shared refusal type, so the editor text names none | patch |
| 6f | Element-Free F5 | A3 claimed the 19 Planned entries declare no placements | Corrected: cites TODO's `pulley-lesson-weight-start`, owned by the early level proof slice, which this rule will refuse on promotion | patch |
| 7a | Verification Gap | Move, Replace and parameter edits lack their own A2 scenario | They compile through the same `ExecuteWorkshop` path, so one Create scenario covers the row (24ag P1) | record |
| 7b | Verification Gap | Worker decode has no own admission test | It uses the same `PhysicsSceneDeclaration` constructor, so A1 covers it | record |
| 7c | Forward-Only | R1 leaves static–static pairs unmeasured | The deleted hollow guard measured dynamic partners only and static–static was never refused, so R1 stands | record |

Pass 2, candidate `3c5d0ff6` (coordinator's findings message, 14 December 2026). Every finding confirmed; none deferred.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| 1 | Blind; Edge Case; Element-Free F2; Verification Gap | The jointed exemption required one endpoint to be the other's root, so a chained hinge supported by another hinge body was refused, and Hollow SDF §1's "own-parent" read two ways | Ruling 46a: the two bodies of a declared joint within one part, both resolving to one `Owner` root, are exempt; A1 adds joined siblings (admitted) and a child joined only to a sibling lying in its root (refused); the enum doc, class summary, test summary, R3 and Hollow SDF §1 state it one way | patch |
| 2 | Edge Case; Verification Gap 5 | The coincident normal was tested in one declaration order only, from a placed rather than authored start, and its comment misdescribed the start | `ABallOnTheCentreOfAStaticSphereRisesOutOfIt` takes the order as a parameter (ball first and sphere first), authors the ball at the centre (admission does not measure dynamic against static solid) and drops `world.Place`; comment rewritten | patch |
| 3 | Verification Gap; Blind | Rounding-scale bounds in tests this slice added, restored or rewrote; the 0.5 mm band called s_slop | Each bound now states defect, predicted value and correct value with the tolerance at most half the gap: the recovery tests' final bands use the 0.5 mm seat band; the oblique static test drops the every-tick monotonic check, takes a 1 mm lateral bound (wrong normal: 4.1 mm) and a 0.02 rad/s spin bound (0.94 rad/s); the penetrated hollow rows take a 0.0028 J energy allowance, a 0.075 m/s momentum residual and an opening bound against the same pair's clear start (committed push: +0.15 m/s; the brief's "relative normal speed ≈ 0" reads the contact point, while the centres of off-centre rim contacts close at about 0.1 m/s in both the clear and the penetrated pair, run log E11); the cadence tolerance is 0.5 mm against the per-tick-push defect's 1.4 mm smallest gap; the band is named the seat band in `BalloonTests` and the recovery tests. Deviations awaiting the coordinator's ruling: the brief's absolute relative-normal-speed bound is replaced by the clear-start comparison above (clear 0.115 and 0.108 m/s closing against penetrated 0.099 and 0.123 m/s); and the shared hollow method's new energy (0.1278 J, was 0.1251 J) and momentum (0.075 m/s, was 1e-4 m/s) bounds apply to all twelve of its rows, the nine clear rows included | patch (deviations flagged) |
| 4 | Verification Gap | The Balloon vacuum test had no refusal control | Inline control: a dynamic ball 0.8 m from the balloon, clear of the standard envelope and inside the vacuum one (both asserted from compiled radii); Construct with Vacuum refused `InitialOverlap` with cause `InitialInterpenetration`; construction and epoch unchanged | patch |
| 5 | Forward-Only | `PlacementPose`'s grid-pose hollow-wall refusal duplicated Construct's rule | Ruling 47: deleted; the deleted branch was reachable only by a dynamic candidate (`Rest` returns unrefused for any other at `engine/PlacementPose.cs:124`), so every pose it refused is one Construct's rule refuses; the lifted pose's `IntoPart` check stays; `PlacementPoseTests.HollowWallAdmissionAgreesBetweenPlacementAndConstruct` rewritten as `AMovingPartInAHollowWallIsRefusedOnceAtConstruct` (composer returns None; Construct refuses with the typed cause). `ICoreGeometry.HollowOverlaps` keeps a production caller (the lifted pose's `Overlaps`), so it stays | patch |
| 6 | Forward-Only; Edge Case | `ICoreGeometry.CreateMaterialQueryWorkspace`, `ICoreGeometry.MaterialSupport` and `CompiledIdentityMap.IsChild` had no production caller | Deleted after grep, with `IMaterialQueryWorkspace` (its only production use was the deleted factory) and `IsChild`'s owner map; tests call `MaterialSupport.Point`, `new MaterialQueryWorkspace()` and assert the compiled body's `Owner` | patch |
| 7 | Edge Case; Verification Gap; Element-Free F3 | The hollow refusal's detail was unasserted; `PalettePlacementTests` used a refusal text no producer emits; the probe called the narrowphase "present" although this slice changed it | `HollowElementTests` asserts the detail names a pipe collider and a ball collider (ids read from the same parts admitted clear); `PalettePlacementTests` uses the current refusal text; the probe row reads "narrower" and cites Spec Change Log 2 | patch |

Pass 3, candidate `f8aba3b9` (coordinator's findings message, 14 December 2026). Forward-Only: nothing blocking; Element-Free: Scoped Pass.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| 1 | Blind 1; Edge Case 1 | The lifted pose's B1 check still refused hollow-wall cuts, so one overlap got different feedback by what lay beneath | Ruling 47a: B1 skips static hollow colliders (`engine/PlacementPose.cs`); hollow overlaps on both paths go to Construct's rule; `ALiftedPartCuttingAPipeWallIsRefusedAndOneInsideItsBoreIsAdmitted` asserts no composer refusal and Construct's typed refusal (applied in the bore). `OverlapsHollow` and `ICoreGeometry.HollowOverlaps` keep production callers: `Overlaps` still meets a hollow when the moving candidate is hollow (B1 against a static solid) and in `RestAbove`/`ClearInterval` for a same-owner hollow feature of the chosen support's part (`Vertical` returns null for hollows, so `:140` never does) | patch |
| 2 | Verification Gap 1; Element-Free F1; Blind 4; Edge Case 2 | The penetrated hollow rows start at s_slop, so recovery never runs and their bounds name a defect none of the 12 rows can produce | Owner decision 24al (14 December 2026): fix the deep pass-through in this slice. `CollideHollow` solves the surface witnesses (`DistanceOnly` renamed `Witness`) and `Overlaps` counts every candidate beyond the slop. `SurfaceWitnesses` refines in both coordinate orders and keeps the deeper, so it no longer loses the deepest point on the other solid's medial crease. A witness's normal is the target-cone direction best aligned with the source's reversed cone, and co-oriented witnesses are dropped (Spec Change Log 7; Hollow SDF §3). The rows read `SurfaceGap`, an independent oracle (circular `MeasuredGap` deleted). The start-depth check runs on the first observed tick. 20 mm starts recover without a stall: FF reaches 0.27 mm and TF 1.77 mm by tick 20, opening at most 1.07 mm per tick. A resting row covers stacked and side-by-side parts (run log E14). Attempts 1 and 2 are in run log E13. The skip never applied to sphere, box, cylinder or plane partners | patch |
| 3 | Blind 5; Verification Gap 2 | The refusal detail's text format was asserted | Dropped; the comment says the cause is read by its enum and the detail is diagnostic text | patch |
| 4 | Blind 2, 3 | No row told `owners[a] == owners[b]` from "either body is a child"; the sibling row's sibling sat off its hinge frames | `ChildJoinedToAnotherPart` (refused) added; the sibling now sits at 4r − 0.4 mm, where the frames put it, clear of the root | patch |
| 5 | Edge Case 3 | Ownership was validated after admission | `InitialOverlapAdmission.Validate` moved to just after `PackageBodyMembership` (a plain move; `PackageBodyMembership` reads `Bodies`, assigned late, so the membership check itself cannot move earlier); the unsorted collider order is kept | patch |
| 6 | Blind; Verification Gap; Element-Free F2 | Cadence note cited the 120/240 Hz gap though the reference is 60 Hz; the atmosphere picker test did not say its rejection is faked; A1 and D rows cited older rounds | Cadence note: smallest compared gap 1.7 mm (120 against 60 Hz); picker comment names the faked client; table rows cite the next round | patch |
| 7 | Edge Case 4 | A same-part joint with connected collision is exempt at any depth | Accepted as designed (ruling 46a, "declared own-parent contacts"); no current part declares a sibling hinge with collision enabled | record |

Pass 4, candidate `0fc01dcc` (coordinator's findings message, 14 December 2026). Every confirmed finding fixed; item B measured and stopped as ruled.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| A | Blind; Edge Case 4 | Blocking: admission went blind to co-oriented hollow depth. Attempt 3 tied `Overlaps` to `WitnessNormal`'s positive-score filter, so two identical dynamic tubes 1 mm apart and two coaxial tubes telescoped were admitted; the margin-0 supporting-pair filter disagreed the same way | One witness search: `CandidateBuffer.DeepestWitness` keeps every witness's gap whatever its normal; `Overlaps` (admission and composer) refuses on it or on any candidate beyond the slop; `Measure` (runtime) emits only opposing witnesses. Hollow SDF §3 states the split. A1 adds the telescoped 0.2 and 0.4 m, 1 mm side-by-side, sleeve and 2.0001 m control rows (the existing rows have no body-order variants, so none were added). `IdenticalHollowSolidsDoNotInventOpposingSurfaceNormals` brackets the 1 mm depth between slops of 0.5 and 1.5 mm and bounds every runtime contact to \|n·x\| ≤ 0.5 and 0.2 mm deep: a frustum pair keeps one or two axial rows at gap 0 at the bore rim lying on the other's top end (n = (0, 1, 0), run log E15), so the row cannot assert zero contacts | patch |
| B | Coordinator | Does a runtime contact hold for deep coaxial or nested pairs at the thinnest admitted wall (1/256 m)? | Measured, no kernel change (run log E15). Thin Tube on Tube end on end: 16 rows at 1 mm, 4 at 2.5 mm, **0 at 4 and 5 mm**. Thin Frustum on Tube: rows at every depth (only radial witness rows at 4 and 5 mm), and it recovers. Thick walls hold at every depth. The contact does not hold at every depth to 5 mm, so this pass stops after A and C, as ruled; attempt 4 goes to the owner | record (stopped) |
| C1 | Coordinator | `AddHollowCandidate` merged by kind as well as point | Merges by point alone; hollow-pair rows rechecked (scoped run 394/394) | patch |
| C2 | Verification Gap | `ADeepFrustumPairSeparatesInsteadOfPassingThrough` duplicated the theory's penetrated rows with a 0.7 mm end bound | Deleted; the theory's penetrated rows end within 10 mm (pass-through: past 72 mm by tick 20; correct: under 2 mm), a value `SurfaceGap` produces | patch |
| C3 | Verification Gap | `StackedAndSideBySideHollowPartsStayAtRest` could not fail without the fix and read two endpoints | Replaced by `AFrustumSlidesLevelAndARingRestsOnATubeEnd`: the friction-0 frustum slide on a tube end, the scene that showed attempt 1's creep, with a slide control; the test run on attempt 1's commit `e2554587` fails it (kicks to 1.46 mrad/s and 0.90 mm/s at ticks 48 and 54), so the bounds are 0.7 mrad/s and 0.4 mm/s over ticks 21–60, under half those values; a ring on a tube end for 5 s, its height above the tube tracked from tick 1 within 5 mm (free fall: 49 mm in 0.1 s). Deviation flagged: the slide reads rates in a window, not excursion from tick 1, because attempt 1's defect is a rate kick, not a drift; the correct kernel's landing transient (0.81 mrad/s, ticks 10–20) is above the spin bound, and a later support change at x ≈ 0.5 m (ticks 110–120: 3.6 mrad/s, 1.34 mm/s) lies outside the 60 ticks (run log E15) | patch (deviation flagged) |
| C4 | Verification Gap | The widened energy bound caught no defect of its own | Deleted; the test is renamed `TwoMovingHollowPartnersExchangeMomentum` | patch |
| C5 | Verification Gap | Depth oracles filtered by `HollowContactSupport.Witness` | `HollowBoundsTests.CheckPair`, `HollowPairsMeasureOffGridGrazingAndSeparatedSurfaces`, `CoincidentOpposedCapsAndRimsRetainDistinctSupportingWitnesses` and `IdenticalHollowSolidsDoNotInventOpposingSurfaceNormals` read every candidate | patch |
| C6 | Element-Free F5 | Contract staleness | D1 notes match the code (1.98 m placement, no energy bound, the 10 mm end bound); the probe's hollow placement guard row reads "narrower", and a row is added for the runtime hollow-pair narrowphase; `HollowBoundsTests.cs` is in the Code Map | patch |
| C7 | Element-Free F6 | `HollowContactSupport`'s doc said the witness is normalled by the solid's distance gradient | States the cone rule, and that a co-oriented witness's depth still counts for admission | patch |
| C8 | Element-Free F7 | `AdmissionRefusedException.Detail` carried ids | `Detail` and its overload deleted; the message carries only the typed reason; R5 and the Code Map follow | patch |
| D | Edge Case 1–3, 6 | Source-normal or gradient guards when the cone is empty or the score not positive; two descent passes too few | Rejected, no change: the guards are condition-chosen second rules (forward-only gate); two passes are speculative, since depth matched truth within 0.01 mm at the stalled poses | record |
| E | Coordinator | Can the Workshop composer place a second hollow part exactly coincident with an existing one? | Answered, no change (run log E15). Of the 18 catalogue parts that declare a hollow collider, 15 are Static (pipe, both bends, funnel, cannon, ball detector and the rest; `elements/elements.bundle.json`); static–static pairs are neither measured nor collided, so neither the composer's rest path nor admission refuses two coincident static pipes. The composer first tries `TubeMouthSnap.Find` (`engine/PlacementPose.cs:102`): at a coincident pose each mover mouth faces the same way as the target's mouth at that spot (180° off, outside the 20° capture), so the snap fires only when the mover's other mouth lies within the 0.45 m capture distance of the target's opposite mouth (a straight pipe whose mouths are at most 0.45 m apart), and then joins them end to end; otherwise the coincident grid pose stands. `Rest` returns the grid pose unless the candidate is Dynamic (`engine/PlacementPose.cs:124`), and `StaticRestGeometry` skips every non-Static instance (`:170`), so a dynamic part on an occupied cell is never lifted onto a dynamic part beneath; it reaches Construct at the grid pose. Each `Dynamic` body that declares a hollow collider also declares a solid enclosing part of it deeper than the 0.1 mm placement tolerance, so a coincident second copy is refused through its hollow collider and the other's solid (corrected in review pass 6: the weight's tori are not at its cylinders' pose, and the linear pusher's slider head also carries a torus; bundle scan in run log E18) | record |

Attempt 4 (owner decision 24am; coordinator ruling 48, 14 December 2026). Routes as above.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| 1 | Coordinator | Push-pass fling: a converged Push face moved a thin tube 8.45 m/s faster than it entered; the energy certificate cannot see it | Ruling 48: a design gap closed by the rise bound, a new trigger of the one stop rule (Push only). Rejected: a rank-tolerance change; a hollow-only generation fix | patch |
| 2 | Coordinator | Tunnelling control: is the crossing the general swept law or hollow-specific? | Hollow-specific: 64 solid controls (thin box, thin disc, solid cylinder and thin tube onto thin plates and thick boxes, static and dynamic, tumbling and rolling at 0.1 and 3 m/s) hold in the plate's frame. The velocity margin reaches the hollow query, but the four-point reduction dropped the regions a moving thin wall reached next; a hollow pair now keeps every candidate | patch |
| 3 | Coordinator | Opposing normals from both faces of one thin wall within the envelope | Present (scene 1's pair, 179.8° apart, both at depth t/2); a supporting pair takes no far face of the wall | patch |

Pass 5, candidate `613bf23f` (coordinator's findings message, 14 December 2026). Narrowed by deletion first, decided by measurement (Spec Change Log 10, run log E17). Routes as above; `reject` = confirmed not a defect, with the reason.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| 1 | Coordinator; Blind; Edge Case | The Push rise bound is a mechanism whose need was never measured without it, with findings of its own (EF-1: `WithinRise` looped over the compliant pseudo-bodies; EF-2: an oblique slider or a damped hinge disc might trip it) | Deleted (step 1); all eleven drops held without it, so EF-1 and EF-2 lapse with the code. Coordinator ruling 48a withdraws ruling 48; the Annex records the Push face's limit, owned by `ENGINE-TUNNEL-QUALIFICATION` | patch |
| 2 | Coordinator; Forward-Only | The unreduced manifold for every hollow partner is a second rule beside main's reduction, never shown needed for each partner | Measured (step 2): main's reduction for every partner crosses four drops, so hollow–hollow pairs stay unreduced and plane, box and cylinder partners are reduced again; the property reason, non-convexity, shared by tube, frustum and torus, is stated in §5.2 item 3 and Hollow SDF §3 (coordinator ruling 49) (reason withdrawn in Change Log 11 / P6-6) | patch |
| 3 | Verification Gap | The drops asserted no crossing but not the fling the slice was opened for; both dynamic lowers floated | Step 0: per-tick displacement beyond committed speed, unpaid speed under §7 Launch, end-on rest band; two rows stand the lower tube on the bench. On `ac57412d` the coaxial drop moves 21.2 mm beyond its speed in a tick (bound 8.8 mm) | patch |
| 4 | Verification Gap | The hollow-pair energy bound was deleted without named coverage | Restored on the nine clear rows, spin included, against the one-body impulse's 0.156 J (allowance half its excess). It passes; on the trees measured no row gained energy | patch |
| 5 | Verification Gap | The 10 mm end bound does not catch attempt 1's 8.2 mm stall | 4 mm. It does not catch the same stall's 3 to 4 mm for a tube against a frustum, which Temporary Penetration admits; recorded in the test | patch |
| 6 | Verification Gap | Side-by-side rest scenes were dropped with attempt 3's rest test | `APartStandingBesideATubeStaysAtRest` (tube and frustum), horizontal drift and turn from admission over 5 s within §7 Creep (0.167 mm). Attempt 1, attempt 3 and this kernel all read 0 drift; the predicted defect (a clearance read as depth, pushed apart at up to v_push) is named in the test | patch |
| 7 | Verification Gap | `AFrustumSlidesLevelAndARingRestsOnATubeEnd` tested two scenes in one fact | Split into `AFrustumSlidesLevelAcrossATubeEnd` and `ARingRestsOnAStandingTubeEnd` | patch |
| 8 | Verification Gap; Edge Case | A1 did not straddle the tolerance for a hollow pair; `IdenticalTubesSideBySideClear`'s summary claimed catches it cannot make | Rows at 0.12 mm (refused) and 0.08 mm (admitted); the summary now says it catches only a proximity guard, not a bounding-cylinder guard | patch |
| 9 | Verification Gap | The far-face rule had no query-level test | `CoaxialThinTubeEndsGiveNoOpposedContactsAtOneWitness` through `HollowContactQuery.Measure`: on `ac57412d` the 3 and 3.5 mm rows return 6 opposed pairs at dot −1 (attempt 1: 22 at 3 mm); this kernel returns none there, and keeps its 8 contacts at 1 mm | patch |
| 10 | Coordinator | No row at the fastest speed Workshop content produces | 50 m/s head-on closing (derivation in Change Log 10 and the row's summary); it holds. Faster hollow pairs, the end-on depth limit and the Push-face check join `ENGINE-TUNNEL-QUALIFICATION`'s contract and `deferred-work.md` | patch |
| 11 | Coordinator | Scope 24al claimed "every depth a Run can reach" and the envelope at every tick, beyond what was measured; it mixed the owner's choice with the coordinator's elaboration | 24al now states the owner's choice, marks the one-rule split as a coordinator ruling, and lists what was measured; the end-on limit is named with its owner | patch |
| 12 | Edge Case | Two identical hollow colliders on one pose read no depth through their own pair | Rejected as a defect: unreachable. Every `Dynamic` body that declares a Tube, Frustum or Torus collider also declares a solid collider of the same body enclosing part of it deeper than the 0.1 mm placement tolerance, so two such bodies with coincident identical hollow colliders refuse through each hollow collider and the other's solid, and static–static pairs never collide (corrected in review pass 6, which found the earlier "solid on the same pose" false for the weight's tori: two weights with coincident hook rings are refused through ring and cylinder; run log E18). Recorded as a Hollow SDF §3 limit owned by `ENGINE-TUNNEL-QUALIFICATION`, whose contract now requires that start shown refused or separating before a `Dynamic` body declares a hollow collider without such a solid | reject |
| 13 | Edge Case | Merge only candidates whose normals agree | Rejected: no scene shows harm from merging by point alone, and a normal condition reintroduces a second merge rule | reject |
| 14 | Coordinator | Which collider of the ball, baseball and weight counts as hollow, and do they move in ordinary play? | Corrected in review pass 6 from a scan of every `Dynamic` body, hinge and slider bodies included (run log E18). The ball's seam torus (R 0.336 m, tube 0.014 m) inside its 0.34 m sphere and the baseball's (R 0.256 m, tube 0.014 m) inside its 0.26 m sphere, both at the sphere's centre; the linear pusher's slider head, a torus (R 0.245 m, tube 0.01 m) at its 0.25 m sphere's centre; and the weight's hook ring (R 0.14 m, tube 0.0175 m, 0.30 m above its main cylinder's centre, its lower arc inside that cylinder) and two rim rings (R 0.3558 m, tube 0.0075 m, 3.4 mm into the cylinder's side), none at a solid's pose. All are `KinematicMode.Dynamic` bodies that move in ordinary play. Every other part with a hollow collider is Static | record |

Pass 6, candidate `cf22de36` (coordinator's repair brief, 14 December 2026; Spec Change Log 11, run log E18). Routes as above; `report` = returned to the coordinator for a decision.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| P6-1 | Edge Case; Verification Gap; Blind | The per-tick fling check gave the impact tick an entry-speed allowance (36.7 mm at 4.4 m/s, 208 mm at 25 m/s), so a 17.6 mm fling on that tick passed | Fixed, by neither of the brief's two mechanisms. Post-contact speed alone counted the travel before contact (8.7 mm against 8.8 on a tick with no fling). An exit-speed allowance in any direction hid fast leaving ticks (about 28 mm on the sideways row). Each moving part's displacement is read off the triangle {0, entry × T, exit × T}, under 8.8 mm; the end-on rows also bound the axial separation at Touching + 8.8 mm on every tick. Largest readings on this kernel: 1.44 mm (TiltedSpinningOntoStatic) and 0 mm above Touching. On `ac57412d`: 9.0, 21.5 and 39.4 mm end on, and 23.5 and 37.8 mm above. The tilted and sideways rows there read 1.0 to 2.3 mm, since they crossed instead, so no fling off end is shown to this check. No row flings, so the STOP condition is not met. The Annex sentence cites both checks for the 50 m/s row | patch |
| P6-2 | Coordinator | `rising` and `unpaid` named the Push fling, which committed velocity never carries; `unpaid`'s start-energy baseline hid gains after an impact | Fixed. `rising` is replaced on the end-on rows by the axial separating speed, whose defect is a committed rebound (1 m/s). `unpaid` reads gain over the lowest energy so far, whose defect is committed energy creation (1 m/s relaunch). Both are kept, because each has a defect the other cannot see | patch |
| P6-3 | Coordinator | `2·acos(|dot|)` cannot resolve the 0.167 mm/1 m Creep turn in f32 | Fixed: 2·asin of the relative rotation's vector part | patch |
| P6-4 | Coordinator | `CoaxialThinTubeEndsGiveNoOpposedContactsAtOneWitness` calls `HollowContactQuery.Measure`, not a defined interface | Deleted. Coverage: the drop Runs' fling and crossing checks (9.0 to 38.2 mm on the kernel without the far-face rule), and the end-on rows at rest within t/2 of Touching for the 1 mm positive case | patch |
| P6-5 | Coordinator | The restored four-point reduction for hollow–plane/box/cylinder pairs has no observation | No test added. `docs/testing-guidance.md` lists no defined interface for a manifold's contact count. The solver diagnostics read is a test interface for conditions no Run can produce, and asserting row counts is forbidden outside architecture guards. The bore rows observe the reduction's outcome, not its count | report |
| P6-6 | Forward-Only; Edge Case; Blind | A convex partner in a hollow bore also has contacts in separate regions with opposed normals, so ruling 49's non-convexity reason may be wrong | Measured: it holds. `ASolidPartAcrossAThinTubesBoreStaysInsideBothWalls` (box and cylinder, driven into a wall or sliding down at 4.4 m/s) reads 0.57, 0.44, 0.20 and −0.10 mm past the bore against 1.95 mm; the sliding cylinder never pressed outward and is the control. The reason is restated as measured in §5.2 item 3, Hollow SDF §3, R7 and the code comment | patch |
| P6-7 | Coordinator | Docs claimed an end-on landing rests within 0.2 mm; the test asserts t/2 | Fixed: Hollow SDF §3 and 24al state t/2, with 0.2 mm recorded as measured | patch |
| P6-8 | Coordinator | "No admitted scene produces" a fast Push face rested on one shape | Fixed in the Push-Out Speed row, the Annex and `deferred-work.md`: not observed in the measured thin-wall hollow drops; general proof owned by `ENGINE-TUNNEL-QUALIFICATION` | patch |
| P6-9 | Coordinator | §5.2 item 3 omitted the sphere exemption | Fixed: a sphere's manifold with a hollow collider is not reduced (as on main) | patch |
| P6-10 | Coordinator | The admission straddle rows' deepest points lie on 33-point witness-grid nodes | Not applied: the premise does not hold. Both tubes are built yawed 0.137 rad (`Yaw`), so the world-X offset's deepest point lies at local azimuth ±0.137 rad, 0.70 of a 0.196 rad cell from one node and 0.30 from the next. The suggested (cos 0.1, 0, sin 0.1) offset would put it at local azimuth 0.237 rad, 0.21 of a cell from a node, nearer | report |
| P6-11 | Coordinator | The clear-row energy note named a defect the velocity-sum check already catches | Fixed: the defect is a momentum-keeping super-elastic exchange (−0.25/+0.75 m/s, 0.3125 J), with the bound half-way, 0.125 + 0.1875/2 J, written from derived constants (superseded in Change Log 12 / P7-3) | patch |
| P6-12 | Element-Free EF6-1 | Engine docs named products as the coincident-hollow precondition, and the list was wrong (the linear pusher's slider head carries a torus) | Fixed: the precondition is now a property of declared geometry. A `Dynamic` body that declares a Tube, Frustum or Torus collider also declares a solid collider of the same body enclosing part of it deeper than the 0.1 mm placement tolerance. A scan of every `Dynamic` body, hinge and slider bodies included, shows six such colliders. Each lies inside a solid of its own body, at least 3.4 mm deep at the default mass (the weight's rim rings; 1.64 mm at 0.25 kg, Element-Free's scan in review pass 7) (run log E18). The brief's wording, "a solid at the same pose", is false for the weight's three tori. Two weights with coincident hook rings are refused through ring and cylinder, and admitted with the rings removed. Triage rows E, 12 and 14 and E17 are corrected | patch |

Pass 7, candidate `d18418bf` (coordinator's repair brief, 14 December 2026; Spec Change Log 12, run log E19). Routes as above; `defer` = recorded in `deferred-work.md` with its owner.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| P6-5 | Coordinator decision | The restored reduction for hollow–plane/box/cylinder pairs has no observation | No contact-count test: no defined interface exposes it. A lost reduction costs solver load, recorded in `deferred-work.md` (`hollow-pair-unreduced-solver-load`) under the performance qualification gate | defer |
| P6-10 | Coordinator decision | Straddle rows on witness-grid nodes | Rejected: its premise was false (the 0.137 rad yaw at `InitialOverlapAdmissionTests.cs:282`) | reject |
| P7-1 | Verification Gap | The far-face rule had no Run-level test: every drop stays within 1.95 mm of the end, and the far face competes from about 2.5 mm | `ACoaxialThinTubeWrittenThreeMillimetresIntoAnotherIsNotFlung`, 3 mm end on: 0 mm off travel, 0 mm turn, 0 m/s and never above Touching (highest 0.497 m) on this kernel; 3.7 mm, 18.2 mm and 24.3 mm above Touching on `ac57412d` (neither thin-wall rule there), failing the turn and height checks | patch |
| P7-2 | Edge Case | No angular fling check | Rim turn beyond max(\|ω\|)·T under 8.8 mm on the drops and the 3 mm row: at most 0.058 mm here; 5.7 to 19.9 mm on `ac57412d`'s CoaxialOntoStatic, CoaxialOntoDynamic, CoaxialOntoStanding and FastCoaxialHeadOn | patch |
| P7-3 | Blind Hunter; Edge Case; Verification Gap | The momentum test's energy check named a defect the opening check catches | Defect restated: a 0.25 N·s exchange impulse along a witness normal turned 75°, momentum kept, no gap opened, 0.155 J; bound 0.140 J, half its excess over the start | patch |
| P7-4 | Coordinator | The triangle check's comment read as a derivation | Restated as an approximation with its margin argued (mid-tick substep velocities can leave the hull) | patch |
| P7-5 | Coordinator | The bore row could pass vacuously | Asserts more than 60 of 120 ticks observed (120 read) | patch |
| P7-6 | Blind Hunter; Verification Gap; Element-Free EF7-1 | The bore test cannot tell the reduction split apart | Sliding rows deleted; driven rows renamed and restated as the inner-wall narrowphase's; kernel comment, §5.2 item 3, Hollow SDF §3 and R7 state what is known; the both-regions-loaded scenario added to the epics contract, `hollow-pair-tunnel-scope` and engine-design-gap item 17 | patch |
| P7-6a | Edge Case #5 | Add an off-centre seated bore row | Rejected: it would not discriminate, for the same reason as the sliding rows | reject |
| P7-7 | Edge Case; Blind Hunter; Element-Free EF7-2 | The coincident-hollow precondition was not enforced | `CatalogueIntegrationTests.GuardEveryMovingHollowColliderIsEnclosedByASolidColliderOfItsBody` at every collider-binding parameter corner; passes, measuring the six hollow colliders E18's scan lists (the weight's three at mass 0.25 and 8 kg), and its positive control (the ball with its sphere removed) is named as unenclosed; renamed with the existing guards' `Guard` prefix; cited by Hollow SDF §3 and the epics contract, the hook-ring measurement cited as E18 evidence. It is a content guard (testing guidance, architecture guards): it applies admission's own overlap measure to committed bundle data, since no defined interface reads one body's colliders against each other | patch |
| P7-8 | Blind Hunter | The sphere exemption was credited to ruling 49 | Attributed to behaviour before the slice (base `WorkshopHollowKernels.cs:54`) in §5.2 item 3 and Hollow SDF §3 | patch |
| P7-9 | Verification Gap | The Annex credited the far-face rule with `ac57412d`'s readings | States that kernel lacked both rules and cites the 3 mm row for the far-face rule | patch |
| P7-10 | Coordinator | Records | Change Log 10 step 2 and pass-5 row 2 annotated; P6-12's depth at the default mass, 1.64 mm at 0.25 kg | patch |
| P7-10a | Edge Case #7 | Restore the query-level far-face test | Rejected: superseded by P7-1 | reject |
| P7-10b | Forward-Only item 5 | Admission's `Posed` uses the raw quaternion where the engine substitutes identity for a zero vector part | reject: no divergence; RefreshCollider (WorkshopCollisionKernels.cs:209) applies the same zero-vector-part rule to both paths (corrected in pass 8, P8-1; the pass-7 deferral was wrong) | reject |

Pass 8, candidate `0f2b719c` (coordinator's repair brief and Blind Hunter addendum, 14 December 2026; Spec Change Log 13, run log E20). Forward-Only: no code violation. Element-Free: scoped Pass, no findings.

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| P8-1 | Forward-Only | Pass 7 deferred item 5, a divergence that does not exist; forward-only findings are never deferred | `RefreshCollider` (WorkshopCollisionKernels.cs:209) applies the same zero-vector-part rule to both paths; entry deleted, P7-10b rejected | patch |
| P8-2 | Verification Gap; Edge Case | The clear rows left the exchange direction unasserted: a witness normal turned up to about 68° passed every check | B's off-line speed under 0.0625 m/s (half a 30° turn's 0.125 m/s), across in every row and vertical on the symmetric rows; at most 3.1·10⁻⁷ m/s; D1's energy note corrected | patch |
| P8-3 | Verification Gap; Edge Case; Blind Hunter | The guard's one control did not exercise enclosure, slider bodies or parameter corners; `measured > 0` proved no coverage; filtering disabled colliders renumbered them | Four controls (sphere removed, sphere shrunk, slider body, weight at 8 kg); measured bodies equal those whose baked lists declare a hollow collider; baked-list indices kept | patch |
| P8-4 | Edge Case; Blind Hunter | The gravity-free rows' separating-speed bound was the 9.81 m/s² Launch, 0.49 m/s | §7 Launch at the 1 m/s² floor, 0.05 m/s, for the 3 mm row and the floating-lower drops | patch |
| P8-5 | Edge Case | The bore theory has no inline control | The note records why none earns its place (rule 5); the sliding row stays deleted | patch |
| P8-6 | Coordinator | Acceptance cases said "Architecture guards: none"; Change Log 11 cited the deleted row and the reduction claim | Guard listed; Change Log 11 annotated with the rename and the narrowed claim | patch |
| P8-7 | Blind Hunter | Each fling bound was half a translation figure, above defect readings the repair records | Per-quantity bounds from `ac57412d`'s smallest readings: 4.52, 2.87 and 1.6 mm; this kernel at most 1.44, 0.058 and −0.2 mm | patch |
| P8-8 | Blind Hunter | The guard's `Posed` restated admission's private posing (checklist item 4) | `InitialOverlapAdmission.Pose` shared, the copy deleted; no behaviour change | patch |

Pass 9, candidate `120a7de6` (coordinator's repair brief, 14 December 2026; Spec Change Log 14, run log E21). Forward-Only: no violation. Element-Free: scoped Pass, no findings. (Moved here verbatim at review pass 10; P9-5's ruling was replaced by P10-1.)

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| P9-1 | Coordinator | The five frustum clear rows left B's vertical speed unasserted | Asserted in every clear row, bound 0.087 m/s where a frustum takes part (taper 0.049 m/s, 30° defect 0.125 m/s); largest 0.0468 m/s; logged per row | patch |
| P9-2 | Coordinator | The guard restated the compiler's descriptor-to-declaration mapping | `WorkshopPhysicsCompiler.Declare` shared by `AddGeometry` and the guard; the copy deleted; no behaviour change | patch |
| P9-3 | Coordinator | The guard's summary claimed a control for every scope | Slider and hinge bodies share one enumeration, covered by the declaring-equals-measured equality and exercised by the slider control | patch |
| P9-4 | Coordinator | The Annex still cited half the 17.6 mm fling | States the current bounds and the 0.05 m/s floor launch, with citations | patch |
| P9-5 | Coordinator | The 1.6 mm rise bound was half a reading the crossing check already catches | §7 Launch's rise at the scene's limit gravity, 12.3 mm and 1.25 mm; every recorded fling reading is caught by at least one check (run log E21); both height checks kept | patch |
| P9-6 | Coordinator | The spec was about 17,000 words against its 8,000-word close budget | Change Log 1 to 13 and triage passes 1 to 8 moved verbatim to the run log, one-line summaries kept | patch |

Pass 10, candidate `28b207c7` (coordinator's repair brief, 14 December 2026; Spec Change Log 15, run log E22). Forward-Only: no violation. Element-Free: scoped Pass, no findings. (P10-1's checks were deleted at review pass 11.)

| # | Layer | Finding | Ruling | Route |
| --- | --- | --- | --- | --- |
| P10-1 | Verification Gap; Edge Case; Blind Hunter | The 1.25 mm rise was mis-sourced: §7 gives Launch's rise only to a body declaring at least 1 m/s², and §3.1's limit gravity is per body | §7 per body: 12.3 mm rise and 0.49 m/s for a tube declaring gravity; 0.05 m/s and 5 mm within the 0.1 s hold for a gravity-free tube; every recorded fling still caught (run log E22) | patch |
| P10-2 | Edge Case | The frustum vertical bound was hard-coded | Computed from the frustum's unit lanes, 0.0870 m/s | patch |
| P10-3 | Edge Case | The Architecture-guards line claimed one control per scope | States the shared slider and hinge enumeration | patch |
| P10-4 | Forward-Only | The spec made the archived KEEP lists binding | Archives are history only; the rulings in force restated in the spec | patch |

- Pass 11, `4bd556a6` (coordinator's brief P11-1 to P11-6; Change Log 16, run log E23): 6 rows, all patch. The launch machinery deleted, with each recorded fling's kept check in E23; the 3 mm row's rest check; the Annex; the absolute taper; the acceptance rows re-cited; the records archived. Blind Hunter's findings are all resolved by the brief: P11-2 covers the 3 mm row's slow ratchet, and P11-1 deletes the hold-check notes, the floating rise placement, the standing duplicate and the energy-bound tightening. Forward-Only: no violation. Element-Free: no engine finding; the re-citation is P11-5. (The deletion over-cut: pass 12 restored the whole-run rise bound and an energy envelope.)
- Pass 12, `0031be28` (brief P12-1 to P12-6; Change Log 17, run log E24): 6 rows, 5 patch and 1 reject.
  - Blind Hunter and Verification Gap: a hop, rebound or ratchet settling by 1 s passed every check (P12-1), and the tilted and sideways rows had no energy check (P12-2).
  - Edge Case: lateral creep and spin at rest (P12-3).
  - The Annex (P12-4).
  - Element-Free: six rows still cited E15, so every row now cites round 29 (P12-6).
  - Rejected (P12-5): a vacuous pass if the step callback never ran. `Step(120)` is a literal, and the harness calls the callback every tick.
  - Forward-Only: no violation.
  - (Pass 13 deleted P12-3's lateral bound and changed its spin check to §5.3's 0.02 rad/s.)
- Pass 13, `8f5f7828` (brief P13-1 to P13-6; Change Log 18, run log E25): 8 rows, 6 patch and 2 reject. Forward-Only and Element-Free: clean. No gameplay defect.
  - Patched:
    - energy creation with a limit-gravity allowance (P13-1);
    - rebound coverage recorded, with no assertion (P13-2, run log E25);
    - §5.3 spin (P13-3);
    - the lateral bound deleted (P13-4);
    - the 0.5 s rest window (P13-5);
    - wording (P13-6).
  - Rejected:
    - Edge Case #2: 0.39 m/s is under Launch's 0.49 m/s;
    - Edge Case #3: the sum over bodies is Island Energy's own form.
  - (Pass 14 found P13-4's coverage claim false and restored a drift bound, and re-based P13-1 on §7 Launch's unpaid speed.)
- Pass 14, `cdc1f342` (Change Log 19, run log E26): 5 rows, all patch. Forward-Only and Element-Free: clean.
  - F1: the drift bound restored (annuli support out to about 44 mm).
  - F2: energy re-based on Launch's unpaid speed.
  - F3: the restitution path cited.
  - F4: the 0.5 s wording.
  - F5: the spin value.

  Owner: this is the final narrow repair. Only Verification Gap and Forward-Only re-check it; later test-design findings in this test go to test-quality-cleanup.

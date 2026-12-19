# Run log: s6f-shape-pair-tables

Append-only run log of [the contract](../spec-s6f-shape-pair-tables.md). Raw output is under `.tools/s6f-evidence/` (gitignored).

## E1 — entry and session environment (20 December 2026, implementation owner)

- Agent: the S6f implementer subagent (agent id `aa3d7a94b2cf21752`), launched by the coordinator **without isolation** in checkout `.claude/worktrees/design-solver-docs`, branch `s6f`, at `fd8bd1734d1532b5fccf2f248b125711d5c55ff3` (origin/main). Roles: planning and implementation; the review step (step 04) is skipped, the coordinator reviews and approves. Not pushed.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): .NET SDK 10.0.403 matching `global.json`, wasm-tools 10.0.114/10.0.100, Node v26.12.1.
- BMAD entry check (`dotnet run --file tools/anvil/VerifyPolicy.cs -- --bmad-check --project-root <checkout> --route Auto`): exit 0, structural findings 0. Raw: `bmad-check.txt`. Render: `_bmad/render/bmad-build-auto/design-solver-docs-b8902e4ecc87/cec5fd03569bb7ead22a/workflow.md` (steps 01–03).
- Parallel lanes: S6e (supply, control and port routing) in `lane-tqc-b`; EL-223's fix batch in a third worktree. S6f touches none of their files.
- Process note: the first evidence file (`bmad-check.txt`) was written by shell redirection and later raw logs by `| tee`; both are raw command captures under the gitignored `.tools/`, no repository file was written that way.

## E2 — capability probe and citation check

- One read-only planning scout (haiku-discovery) listed consumers; its report was weak and every citation in the Code Map was re-read on fd8bd173 by the owner. Corrections to the scout: `MaterialSurface.DerivativeBounds` exists (`MaterialSurface.cs:19`), and so does placement's refusal (`PlacementPose.cs:180-200`). Corrections to the draft: the declaration-to-physics map lives in `DeclaredColliderValues.cs:19-52`, not `BundleGeometry.cs` (its switch is over `GeometryComponent`); `engine/gpu/DeclaredPhysics.cs` has no shape switch; `PassageSensorTracker.Create` measures 21, not 23.
- Direct consumers beyond the owned files: `InitialOverlapAdmission.cs:51-52` (`WorkshopCollisionKernels.IsHollow`), `WorkshopPhysicsEngine.Chambers.cs:158` (`Partner`), `CoreGeometry.cs:13-14` (HollowContactQuery), `MaterialSweepQuery.cs:23,38,54` (`MaterialSupport.Point`, `MaterialSurface.Count`, `SurfaceDistance`), `WorkshopPhysicsCompiler.cs:80` (`ExtractedCollider.Admit`), `BundleValidator.cs:673` and `CatalogueIntegrationTests.cs:416` (`ColliderDescriptor.Hollow`).
- No missing capability, no open owner decision. Tier: engine.

## E3 — replan, audit 6 dispositions and planning self-check

- Replan: the draft's intent was rewritten under the coordinator's brief (re-verify every citation against fd8bd173; stay within the shape-pair half after coordinator decision 42) and S6e's replan precedent; Spec Change Log entry of 20 December 2026.
- Audit 6 dispositions: the refusal list is carried into Always; the stale citations are corrected (E2); the "16 cells / 9 functions" count is restated as 15 contact cells served by 9 functions plus the no-contact `(Plane, Plane)` cell; the hollow pre-branch is folded into the table (decision "No hollow pre-branch"); the F1/F1e Run requirement is one Run theory in both declaration orders; the undefined-value behaviour is a typed accessor refusal plus the existing ingest refusal; the allocation row is limited to no-contact layouts because `ContactPoint` is a class.
- Advisor consulted once before the replan: make the contract durable first, take two baselines before any production edit, keep each layer on its own enum, keep arithmetic identical and move only selection.
- Planning self-check (Ready for Development): intent and boundaries complete; every I/O row has a named test with a control and boundary; the Code Map cites every replaced site and every kept single comparison; tolerances name their defect; no owner decision open; budget within 6,000 words. **Pass** (implementer self-check; the planning Scoped Pass is the coordinator's).

## E4 — baselines on fd8bd173 (before any production edit)

- **AC1, CA1502 at 12** (S6e's procedure: a `.tools/s6f-evidence/ca1502-12/tools/anvil/VerifyPolicy.cs` copy with `MaximumComplexity = 12`): 336 violations, coupling 0. Raw: `ca1502-12-baseline.txt`. Targeted members: `HollowContactQuery.SurfaceTangent` 25, `SurfaceWitnesses` 25, `MaterialSurface.Point` 23, `HollowSolid.FeatureProjections` 22, `SmoothClosestWall` 22, `WorkshopCollisionKernels.GenerateManifold` 21, `PassageSensorTracker.Create` 21, `IsInternalFeature` 21, `RollingGeometry` 20, `CylindricalContainmentQuery.Contains` 17, `SurfacePoint` 16, `PlacementPose.Overlaps` 15.
- **AC4 harness** (scratch `CuriousContraptions.tests/S6fHotPathProbe.cs`, never committed; copy at `hotpath/S6fHotPathProbe.cs`): R2 `MixedPile` through `LawWorld.Step` with the production engine, Debug, wall time per tick from the observe callback, `RowDiagnostics.CandidatePairs` and `ContactsProduced` summed. The first configuration (240 settle + 1,000 timed) took about 7 minutes per process (444 ms/tick on one process, `ac4-baseline-1.log` overwritten later) and was stopped after one process; the measured window became the first 360 ticks from release, the fall and impact phase that reaches every solid cell of the pile. Five processes:

  | Run | ns/tick | pairs | contacts | bytes/tick |
  |---|---|---|---|---|
  | 1 | 16,521,202 | 13,370,133 | 330,789 | 1,433,709 |
  | 2 | 16,453,234 | 13,370,133 | 330,789 | 1,433,641 |
  | 3 | 15,623,037 | 13,370,133 | 330,789 | 1,433,687 |
  | 4 | 16,229,133 | 13,370,133 | 330,789 | 1,433,803 |
  | 5 | 16,120,972 | 13,370,133 | 330,789 | 1,433,768 |

  Median 16,229,133 ns/tick; slowest 16,521,202 ns/tick (the AC4 bound). Raw: `ac4-baseline-{1..5}.log`.

## E5 — implementation and predictions (before the first ShapeRouteTests run)

- Tables landed: declaration rows (`ColliderShapeRows`), geometry and profile rows (`ShapeGeometry`), simulation shape rows and the 49-cell pair table (`ShapeRoutes`), the private placement shape table (`PlacementPose.ShapeRows`, `Placements`) and the extractor's proxy table (`SceneGeometryExtractor.ProxyShapes`).
- Build fixes: IDE0060 (unused parameter) on four method groups used as table delegates; each signature was narrowed and the table wraps it in a lambda with discards.
- Process deviations: (1) the `HollowContactQuery.Collect` replacement was validated by anvil on a first text and written as the keyed `PartnerCollectors()` build, validated after the write; (2) `ShapeRouteTests.cs` was validated by anvil and written with one change (the falling body declared with `var` after the optional support instead of a `default` pre-declaration); (3) a placeholder draft under `.tools/s6f-evidence/` was written without validation and removed unused; (4) this E5 entry was first written before its anvil validation, then validated with this amendment.
- Predictions: F1 all 24 rows rest within 0.01 m with their controls below −0.1 m (the cells are the baseline's functions, reached through the table in the same orientation). F2 upright support 0.2, 0.2, 0.15, 0.1, 0.1, 0.1 and turned 0.2, 0.1, 0.25, 0.3, 0.3, 0.4 (sphere, box, cylinder, tube, frustum, torus); surface distance upright 0.8, 0.8, 0.85, 0.92195, 0.91241, 0.94403 and turned 0.8, 0.9, 0.75, 0.7, 0.70711 (the frustum's outer bottom corner), 0.6; containment Inside at +2 mm and Outside at −2 mm for every finite kind; Plane refused with "Support requires a finite collider." and "A rigid union requires finite collider surfaces.". F3 the six admitted kinds with their lanes, three refusals, the undefined shape refused. F4 zero bytes for the 49 lookups and the 14 no-contact solid cells. F5 passes.

## E6 — first runs, a defect, AC1

- First affected run (`affected-1.log`, `CuriousContraptions.tests` filter, before `ShapeRouteTests` existed): 1 failed of 1,217. `WorkshopPhysicsLawCylinderTests.ALogPitchingOnAStandingCylindersCapIsUntouchedByRollingResistance` saw the cap's contact supports on the wrong sides. Cause: `ShapeRoutes.Cell` registered a same-kind pair twice, and the second (swapped) write overwrote the first, so `(Sphere, Sphere)`, `(Box, Box)` and `(Cylinder, Cylinder)` passed their colliders in reverse declaration order. Fix: the swapped reverse cell is written first and the declared order last, so a pair of one kind keeps declaration order. F5 now asserts the argument-order contract (same solid kind unswapped; two different solid kinds opposite; hollow route takes the hollow collider second); F1 could not see it (the rest is symmetric). Observable effect before the fix: rolling resistance and supports applied to the wrong side of same-kind pairs.
- `ShapeRouteTests` first run: 50 of 51 passed with the cylinder test; F5 failed on its own scratch size (`HollowContactQuery.Capacity`, 152) and was corrected. Every F2 prediction held, the turned frustum's corner distance (0.70711) included.
- Affected run 2 (`affected-2.log`, solution, the contract filter plus `Catalogue`, `InitialOverlap`, `Containment`): 0 failed, 0 skipped (CuriousContraptions.tests 1,253; BundleElements.Tests 165; Coverage.Tests 61; E2eRunner.Tests 11).
- AC1 first measurement: `PassageSensorTracker.Create` stayed 21 (the switch expression had not been counted) and two moved members reported above 12 (`HollowSolid.SurfacePoint` 13, `WorkshopConstraintSolver.HollowRolling` 15). Fixes: `Create`'s participant loop became `OwnedReach`; `SurfacePoint` splits into its quadrilateral half `QuadPoint` (as `SurfaceTangent`/`QuadTangent`); `HollowRolling`'s radius cap and support choice became `CappedRadius` and `CurvedSurface` (same arithmetic).
- AC1 final (`ca1502-12-candidate.txt`): 330 violations (baseline 336), coupling 0. Targets: `GenerateManifold` no line (21), `MaterialSurface.Point` no line (23), `PassageSensorTracker.Create` 18 (21), `SurfaceTangent` no line (25), `SurfaceWitnesses` 21 (25), `FeatureProjections` 18 (22). Other changed members: `SmoothClosestWall` 15 (22), `PlacementPose.Overlaps` 14 (15), `SceneGeometryExtractor.BakeProxy` 17 (21), `CylindricalContainmentQuery.Contains`, `RollingGeometry` and `HollowContactQuery.SurfacePoint` no line. No added member above 12. **Pass.**
- Affected run 3 (`affected-3.log`, after the AC1 extractions): 571 of 572; F4 counted the tables' one-time static construction (2,240 B) because it ran first in its process. F4 now makes one warm-up lookup before its window; rerun alone and with its class: pass.

## E7 — AC4 on the candidate

- Unpaired candidate set (`ac4-candidate-{1..5}.log`), taken while the other lanes were building (load average about 14, another lane's maintainability gate running): 18,992,065 / 19,970,002 / 25,507,845 / 16,365,187 / 24,185,675 ns/tick, median 19,970,002; pairs 13,370,133 and contacts 330,789 in every run. The spread (16.4 to 25.5 ms) is machine contention, not a measurement of the change, so E4's quiet-machine bound cannot be compared with it.
- Paired measurement (procedure change, recorded here): fd8bd173 built in a temporary detached worktree outside the checkout (scratchpad, removed afterwards) with the same probe, and baseline and candidate processes alternated five times under the same load (`ac4-paired-{baseline,candidate}-{1..5}.log`, each opening with its `uptime`; load averages 10.4 to 26.9):

  | Pair | baseline ns/tick | candidate ns/tick |
  |---|---|---|
  | 1 | 26,027,964 | 22,844,715 |
  | 2 | 18,512,296 | 17,750,838 |
  | 3 | 17,491,245 | 16,633,504 |
  | 4 | 16,693,170 | 16,853,316 |
  | 5 | 16,028,954 | 16,303,644 |

  Baseline median 17,491,245, slowest 26,027,964; candidate median 16,853,316 (below the baseline median and the slowest baseline). Pairs 13,370,133 and contacts 330,789 in all ten processes, equal to E4. This is a recorded, non-gating measurement (coordinator ruling, 20 December 2026, E12: AC4 is not a required-now gate), of solid cells only, because R2 has no hollow colliders. The quiet-machine E4 bound (16,521,202) is not re-established: the candidate median is 2 % above it under load, while every pair shows no slowdown attributable to the tables.
- The scratch probe `CuriousContraptions.tests/S6fHotPathProbe.cs` is deleted from the checkout (copy kept at `hotpath/S6fHotPathProbe.cs`).

## E8 — full local round 1

- Script `.tools/s6f-full-round.sh` (the delivery-workflow local-test-authority sequence: restore, the five nonincremental compiler-log builds into `CSHARP_STATIC_GATE_BINLOGS`, the maintainability gate, the registration filter, the deferral-filtered solution round), under `caffeinate -i`; `git add -N` on the new files and `git diff --check fd8bd173…` (exit 0) first.
- Builds: playtest, solution and web 0 warnings, 0 errors; both tool builds succeeded. Maintainability gate: both canaries, violations 0, **PASS**. Registration filter: 0 failed, 0 skipped (CuriousContraptions.tests 520, E2eRunner.Tests 97, BundleElements.Tests 206, Coverage.Tests 83, WorkerAotGuard.Tests 17).
- Full round: CuriousContraptions.tests 8,221 passed and **1 failed** of 8,222 (baseline 8,172 + 50); E2eRunner.Tests 374, BundleElements.Tests 332, Coverage.Tests 131, WorkerAotGuard.Tests 17; total 9,076 (9,026 + 50); skipped 0. The failure: `HalfPrecisionGuardTests.GuardNoHalfPrecisionTypeCodecOrLaneRemainsInCodeOrSchemas` refuses the identifier `Half` (the f32-everywhere guard), which `ShapeRouteTests` used for its body size constant and a tuple field. Renamed `Size` and `Extents`; no behaviour change. Round 2 follows on the renamed file. Evidence: `round-1/`.

## E9 — full local round 2

- Same script and counts as round 1 (builds 0 warnings; gate PASS; registration 0 failed): CuriousContraptions.tests 8,221 of 8,222, the same guard failing on the remaining `Half` identifier, the extractor's `ProxyShape.Half` field (round 1 listed it too; its report was read truncated). Renamed `ProxyShape.Extents`. Every added line of the diff was then scanned for the guard's words (none left in code); the guard, extractor and route tests pass on the rebuilt tree (CuriousContraptions.tests 81, BundleElements.Tests 79, 0 failed). Evidence: `round-2/`. Round 3 follows.

## E10 — full local round 3 (the candidate)

- `env.log`: 2026-12-19T20:45:17Z UTC (20 December local), HEAD fd8bd1734d1532b5fccf2f248b125711d5c55ff3 with the candidate's working-tree changes listed by `git status --short`; SDK 10.0.403, Node v26.12.1; `CSHARP_STATIC_GATE_BINLOGS` set, holding playtest, solution, web, check-staged-tests and verify-policy binlogs. `git diff --check fd8bd173…` exit 0 before the round.
- Builds: playtest, solution and web 0 warnings, 0 errors; both tool builds succeeded. Maintainability gate: **PASS** (violations 0). Registration filter: 0 failed, 0 skipped (CuriousContraptions.tests 520, E2eRunner.Tests 97, BundleElements.Tests 206, Coverage.Tests 83, WorkerAotGuard.Tests 17).
- Full round: **0 failed, Skipped 0** in every project: CuriousContraptions.tests 8,222 (8,172 + 50: F1 24, F2 14, F3 10, F4 1, F5 1), E2eRunner.Tests 374, BundleElements.Tests 332, Coverage.Tests 131, WorkerAotGuard.Tests 17; total 9,076 (9,026 + 50). **AC2 and AC3 Pass.** Evidence: `round/`.
- Closing scan (`git grep` for `IsHollow`, `AsSolid` and Tube/Torus/Frustum kind comparisons): only the contract's kept single comparisons remain (`BundleValidator.cs:530`, `HollowContactQuery.cs` `CollideBoxHollow`'s Tube test) and test-local reads. `HollowSolid.IsHollow`, both `IsHollow` predicates and `AsSolid` are gone.
- Shared-file touches outside the owned tables: `BundleValidator.cs` (one `Enum.IsDefined` guard before `ColliderDescriptor.Hollow`, so an undefined declaration kind keeps its recorded validation error instead of throwing), `InitialOverlapAdmission.cs` and `CatalogueIntegrationTests.cs` (the `IsHollow` calls read the shape row).
- Candidate commit `adb007d1` through the hook (its scoped tests: 151 passed, 0 failed, 0 skipped; hook log `commit-hook.log`).

## E11 — after the candidate commit (records only)

- Docs scan: no current doc names a deleted symbol (`IsHollow`, `AsSolid`, `ColliderExtent`, the replaced switches); the design and roadmap docs already describe the shared pair table. Only historical audits mention `GenerateManifold`.
- Lane overlap (S6e `lane-tqc-b`, S6g `lane-basketball-seam-flush`, EL-223 `el-223-scoop`, each including uncommitted work): code overlap is `BundleValidator.cs` alone, in separate hunks (S6f :670-677; S6e :616-633; S6g other hunks); records overlap on `TODO.md`, `sprint-status.yaml`, `deferred-work.md`; EL-223 only on `sprint-status.yaml`. The contract's "shares no file" sentence is corrected.
- AC4 is recorded as open for the coordinator (Spec Change Log, 20 December implementation entry): the paired procedure is the implementer's change.
- Process note: one `sed -i` was typed against `/dev/null` while locating a contract cell; it failed ("in-place editing only works for regular files") and changed nothing, but it is against the Edit/Write-only rule.
- **F4 per-cell allocation** (same scratch, 1,000 calls after one warm-up, separated layout, `List` pre-sized 64): 0 bytes for 14 of the 16 solid cells; `(Box, Plane)` and `(Plane, Box)` 120,000 bytes per 1,000 calls (120 B per call; the box-plane kernel's own allocation, unchanged by S6f and outside F4's zero set). Raw: `f4-baseline.log`.

## E12 — review round 1 fix batch (20 December 2026)

- Inputs: blind review Pass and informed review Fail on 304c741b, no behaviour defect; the coordinator's rulings of 20 December 2026 under owner delegation (AC4 non-gating; the box–plane allocation deferred to `ENGINE-TICK-ALLOCATION`, owner the engine queue, citing E11 and `f4-baseline.log`). Contract: Spec Change Log, Decisions, Review Triage Log.
- Code: `ShapeGeometry`'s refusing Plane columns pass `s`, `shape` and `scene` again; the geometry row gains `RoundSideOnAxis` and `AddPartnerMeasured` reads the partner's distance column (its callers pass only box and cylinder partners); `HollowContactQuery`'s collectors and `PlacementPose`'s map derive their hollow entries; `PlacementPose`'s rows are four named instances carried by `Posed` (the private `Shape` enum, the rows' `Kind` and the index are deleted); `ColliderShapeRows` and its row types are internal and their tables are keyed at construction, with one `HollowRow` helper.
- Predictions before the first run: F6 rests at −0.2 m (ball in the lying Tube), −0.1246 m on the axis (ball in the funnel) and 0.3 m (Frustum ring on the Tube end) in both orders, controls falling; F7 `Inside` at 0.318 m and 0.414 m, `Outside` at 0.314 m and 0.410 m; F8 rests at the face top plus 0.1, 0.05, 0.08, 0.06, 0.05 and 0.07 m, and refusals for Plane, Capsule, Mesh, 9 and 255; the refusal parameter names `shape`, `shape`, `s`, `scene` and `partner`; every undefined-value refusal with its message.
- Builds: test project and solution incremental, 0 warnings, 0 errors (`fix-build.log`). An earlier attempt failed on `Keyed`'s type inference (CS0411) and on the four F5 lines that read the now internal rows; both fixed before any run.
- Runs: `ShapeRouteTests` and `PlacementPoseTests` 115 passed, 0 failed, 0 skipped (ShapeRouteTests 59: F1 24, F2 14, F3 11, F4 1, F5 1, F6 6, F7 2; PlacementPoseTests 56, F8 11 of them) (`fix-1-routes.log`), as predicted. Affected filter across the solution (Hollow, Material, Passage, Containment, Placement, ShapeRoute, HalfPrecision, Catalogue, Collider, Extract, WorkshopPhysicsLaw, Rolling, InitialOverlap, BallDetector, Bundle, SceneGeometry, ThinWall, Weight, Gyroscopic, CompoundMass, Declaration): Coverage.Tests 62, BundleElements.Tests 332, E2eRunner.Tests 39 passed; CuriousContraptions.tests 2,143 passed and 1 failed, `WireSchemaGuards.NoWorkerCompileReferencesAnAuthoringDeclaration`, which refuses to run without `CSHARP_STATIC_GATE_BINLOGS` (the filter's `Declaration` term selected it; it needs the five compiler logs of the full round, where it runs); Skipped 0 (`fix-affected.log`).
- Closing scan of the seven physics values (Sphere, Box, Plane, Cylinder, Tube, Frustum, Torus) over the production sources: the comparisons left are exactly the contract's kept list, now with reasons and the fix tree's lines (`CollisionKernels` 601, 605, 606 and 1897; `HollowKernels` 92 and 100; `HollowContactQuery` 464, shifted from 469 by the `AddPartnerMeasured` change; `MaterialSweepQuery` 20-21; and the validity checks); every other match is a construction or a table key.
- Guard words: no added code line names `Half`, `HalfBits`, `Float16` or `f16`; `git diff --check HEAD` exit 0.
- Count prediction for the merged full round (main ebf5d773: CuriousContraptions.tests 8,294, total 9,154): +70 (the +50 of the candidate, F3's eleventh row, F6 6, F7 2 and F8 11) gives 8,364 and 9,224.
- Fix commit `9c1ca14e` through the hook (its scoped tests: 151 passed, 0 failed, 0 skipped; `commit-hook-fix1.log`).

## E13 — main merged and the merged full round (20 December 2026)

- Publication token received from the coordinator (S6e published; origin/main `ebf5d77316795aaef098ee4b0ac8683c0be11553`). One merge, `git merge --no-commit --no-ff origin/main`, then `git commit` through the hook (151 passed, 0 failed, 0 skipped; `commit-hook-merge.log`): merged SHA `eb0cf697f728eb42bdfc322e7f26413dba4f8070`.
- Conflicts, both sides kept: `TODO.md` (main's text, with the S6f line set to in review), `sprint-status.yaml` (main's text, s6f set back to in-progress) and `deferred-work.md` (both sides' entries). `BundleValidator.cs` merged cleanly; main adds no shape comparison, and the kept `BundleValidator` lines move to 468 and 539 (contract updated in the merge commit). Incremental build of the merged tree before the commit: 0 warnings, 0 errors (`merge-build.log`).
- `env.log`: 2026-12-19T22:05:19Z UTC (20 December local), HEAD `eb0cf697`, clean status; SDK 10.0.403, Node v26.12.1; `CSHARP_STATIC_GATE_BINLOGS` set. `git diff --check origin/main` exit 0.
- Builds: playtest, solution and web 0 warnings, 0 errors; both tool builds succeeded. Maintainability gate: **PASS** (violations 0). Registration filter: 0 failed, 0 skipped (CuriousContraptions.tests 521, E2eRunner.Tests 97, BundleElements.Tests 208, Coverage.Tests 87, WorkerAotGuard.Tests 17).
- Full round: **0 failed, Skipped 0** in every project: CuriousContraptions.tests 8,364, E2eRunner.Tests 374, BundleElements.Tests 334, Coverage.Tests 135, WorkerAotGuard.Tests 17; total **9,224**, equal to E12's prediction (main 8,294 / 9,154 plus 70). **AC2 and AC3 Pass on the merged tree.** Evidence: `round-merged/`.
- Records commit `acfc0bdd` (documents only; hook 151 passed, 0 failed, 0 skipped; `commit-hook-records2.log`).
- Blind recheck nit (repair policy): the F8 comment in `PlacementPoseTests.EveryColliderKindRestsByItsPlacementRowOrIsRefused` claimed the closest two reaches differ by 10 mm, but the Box and the Torus both rest at 0.05 m. The comment now states what catches those two wrong rows: a Torus on the box row takes its 2π sweep lane as a half-extent and fails the bench check, and a Box on the hollow row throws on its missing profile. The change is comment-only, so it does not affect the `eb0cf697` round or its counts.

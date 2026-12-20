# Run log: engine-spatial-queries

Append-only run log of [the contract](../spec-engine-spatial-queries.md).

## E1 — entry and planning (20 December 2026, implementation owner)

- Launched by the coordinator in worktree `.claude/worktrees/lane-tqc-b`, branch `engine-spatial-queries`, baseline origin/main `ebf5d77316795aaef098ee4b0ac8683c0be11553`; clean at entry. Phase 1 is planning only; no source edited.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): node v26.12.1, dotnet 10.0.403.
- Render: `_bmad/render/bmad-build-auto/lane-tqc-b-a66e6c3129d9/3c6610a00bf5da8e703a/workflow.md` (rendered without failure).
- `--bmad-check --route Auto` at entry: structural findings 0; semantic layers required for the engine tier (blind hunter, edge-case hunter, intent alignment).
- Contract length at planning: 4,257 words (budget 6,000), after the planning advisor pass (segment-cast budget and `Unresolved` crossings, the E1–E3 interface and oracle note, E4 placement, D6 and D10 wording, AC4 basis).

## Capability probe

Planning-scout lists on `ebf5d773` (anchors are line numbers on that tree; the contract cites symbols).

**List 1 — capabilities.**

| Capability | Symbol | Status | Test through a Run |
|---|---|---|---|
| Contact pair finding | `WorkshopPhysicsEngine.PrepareBroadphase` `:718`, `WorkshopDynamicBvh` | present, narrower (rebuilt each substep, fixed 64 m/s fattening, +Y plane bounds `:737`, tree order) | every lesson; `RowKernelDiagnosticsTests.R2sCandidatePairsPerContactStayWithinTheReplacedEngines` |
| Joint collision exclusion | `AddCandidatePair` `:782` (scans `_joints`, `_revoluteJoints`) | present, untested | none found |
| Guides | `ApplyGuides` `:916` (dynamic bodies × guides × colliders `:949`) | present, tested | `IndependentResidenceGuideTests.StandalonePlanarGuide_AppliesCentringAcceleration_WithoutProducingCapture`, `TransformedFrames_…`, `TargetFiltering_…` |
| Compliant surface force and states | `ApplyCompliantMembranes` `:1216`, `UpdateCompliantContacts` `:1265`, `SampleMembrane` `:1350` | present, tested; side re-entry under the bed untested | `TrampolineTests.ADroppedBasketballCompressesTheMembraneAndIsLaunchedUpWithoutEnergyGain`, `AGrazingBallReboundsAlongTheNormalWithoutThrowOrWedging`, `ATiltedBedLaunchesAlongItsRotatedNormalTowardsTheTarget` |
| Airflow receivers and line of sight | `GatherSourceBranches` `.Airflow.cs:111`, `AirflowLineClear` `:150` | present, tested | `AirflowGeneralityTests.OneOfFourOccludedSamplesRemovesItsOwnQuarterOfDemand`, `FanIntegrationTests.TheFansOwnRingAndPostDoNotShadowItsStream` |
| Rotary captures | `GatherRotaryBranches` `.RotaryAirflow.cs:41` | present, tested | `RotaryCaptureRowTests` |
| Chamber occupancy, seat | `ChamberOccupancy` `.Chambers.cs:82`, `SeatInChamber` | present, tested | `ChamberOccupancyTests.CurrentMaterialDeterminesOccupancyAndSeatingThroughTransport`, `CannonIntegrationTests` |
| Exit clearance | `PayloadExitClearance` `.Chambers.cs:152` (payload colliders × all colliders) | present, tested | `CannonIntegrationTests` |
| Gas inventory mass | `RefreshInventoryMasses` `.Gas.cs:47` (rows × stores) | present, tested for one store; two stores untested | `GasCapabilityTests.PreparedSealedInventoryConservesMassAndAdiabaticEnergy` |
| Material sweep and containment | `engine/gpu/MaterialSweepQuery.cs`, `MaterialQueryWorkspace` | present, tested | chamber and airflow tests above |
| Pair counters | `SolverDiagnostics.RecordPairs` | present, tested | `RowKernelDiagnosticsTests` |
| Persistent / static trees, 4-wide nodes, region, point and segment queries, crossings, query counters, R4 fixture | — | missing | — |

The story's "`AirflowLineClear` and its own test": no test names or exercises `AirflowLineClear` alone (searched `LineClear`, `LineOfSight`, `Occlud`); the occlusion tests above are behaviour tests and stay.

**List 2 — direct consumers of the changed paths.** L3 narrowphase (`GenerateContacts`, `AdvanceSpeculativeSphereContact` probes only found pairs), `RowAssembler` and `ContactRowAssembly` (canonical point sort), `RowDiagnostics.RecordPairs`, the row-kernel fixtures; airflow branches feed `RowAirflowStep` (S6g edits it; this story does not); chamber phases feed `FiniteWork`; compliant reads feed the presentation read (`CompliantSurfaceRead`), unchanged.

**List 3 — open decisions.** Decided in the contract: D1 (4-wide now, against the alternative of moving the layout to ENGINE-SOA-SIMD and amending DOC §5.1), D10 (guide origin reach; compliant footprint prism over the whole height instead of the stroke-only volume batch C names, because the arrival rule classifies a sample from above at any height, so the prism is correct at every speed without depending on the integration's speed clamp; the planning claim that the integration bounds no per-substep travel was wrong, `IntegrateBodies` calls `ClampVelocity`, corrected in the contract's change log entry 3), D11 (exact line of sight), D12 (cone region owner). None needs the owner.

**List 4 — shape and tier.** Engine tier; one slice in three groups; pre-authorised split G1 | G2 + G3.

## Scan inventory on `ebf5d773`

Each loop the contract deletes, by symbol (`SIM/WorkshopPhysicsEngine*.cs`): `PrepareBroadphase` rebuild `:720`–`:778`; `AddCandidatePair` joint loops `:789`–`:798`; `ApplyGuides` `:919`, `:925`, `:949`; `ApplyCompliantMembranes` `:1222`; `UpdateCompliantContacts` `:1271`; `SampleMembrane` `:1350`; `.Airflow.cs` refresh-all `:93`, receivers `:114`, `AirflowLineClear` `:158`; `.Chambers.cs` refresh-all `:17`, `:89`, `:104`, `:114`, `:129`, `:155`, `:166`, `:170`; `.RowCapture.cs` refresh-all `:232` (folds into sync); `.Gas.cs` store loop `:56`. Kept, with owner: `CommitResidence` (ENGINE-SENSOR-VOLUMES), `.RowCapture.cs:55` `LoadContactWorks` targets (ENGINE-CONTACT-OBSERVATIONS); integration and load loops `:260`, `:1018`, `:1180`, `.RowCapture.cs:220`, `:259`; `.Retention.cs:38`, `:52`; `.Extrusions.cs:12` (admission).

## Overlap with the parallel lanes

- S6f (`design-solver-docs`, `fd8bd173..304c741b`): shared files `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs`, `ShapeRoutes.cs` (new in S6f), `engine/gpu/ShapeGeometry.cs` (new in S6f), `WorkshopConstraintSolver.cs`, `WorkshopCollisionKernels.cs` (read), `engine/gpu/HollowContactQuery.cs` (read), `CuriousContraptions.Core/RuntimeSources.props`, `deferred-work.md`, `TODO.md`, `sprint-status.yaml`.
- S6g (`lane-basketball-seam-flush`, uncommitted on `cf3b862b`): shared files `WorkshopPhysicsEngine.cs`, `TODO.md`, `sprint-status.yaml`; read only: `WorkshopPhysicsEngine.RowAirflow.cs`, `.Supply.cs`, `engine/gpu/PhysicsGpuAbi.Airflow.cs`, `PhysicsGpuAbi.Chambers.cs`.

## Implementation, pre-merge (20 December 2026)

Work that does not touch S6f's or S6g's files, on baseline `ebf5d773` (no merge yet; the one merge waits for the coordinator's token after S6g publishes).

- New: `QuadBvh.cs`, `SpatialIndex.cs`, `SpatialQueries.cs`, `SegmentCrossings.cs`, `WorkshopPhysicsEngine.Spatial.cs` (props lines added). Rewritten on queries: airflow receivers and line of sight (one batched cast per source, rotary samples in the batch; `AirflowLineClear` deleted), chambers (`Region` occupancy, body→collider ranges, swept-box exit clearance; `BodyRegionOverlap` deleted), gas store index; the refresh-all loops in airflow, chambers and row capture fold into `Spatial.Sync()`. `PrepareBroadphase` still runs until the merge: deleting its call now would leave it and `AddCandidatePair` unused in `WorkshopPhysicsEngine.cs` (IDE0051 is an error), which S6f edits.
- Contract revisions found while implementing: Spec Change Log entry 4 (D2 disabled colliders in the trees, D7 wording, D9 budget 4,096, D10 receiver reach, D13 per-tick counters).
- Defects found by the new tests and fixed: (1) E1 on both seeds: a dynamic–static pair whose margin boxes overlapped only within the static slop was missing, because static leaves hold tight boxes and the pair query did not grow by the static margin; the static-tree query now grows by the slop. (2) E3's 5 µm tube graze returned `Unresolved` with the 1,024 budget (predicted before the run: about 1,300 evaluations); the budget is 4,096.
- Process note: two one-line build fixes (`using CuriousContraptions.Gpu;` in `SpatialIndex.cs`, a qualified `ColliderShapeKind` in `SpatialQueries.cs`) were applied before their Anvil validation and validated immediately after (both allow); so was the ignored scratch commit message `.tools/esq-wip-commit-msg.txt` (allow).
- Checks: Core build 0 warnings; the test project build 0 errors (the element bundler's isolation scan flagged a local named `receivers`, renamed `rows`); the affected capability tests (`Airflow|Chamber|Gas|Cannon|Balloon|Fan|FiniteWork|Rotary|RowKernel`) 528 passed, 0 failed, 0 skipped, before the two fixes above; `SpatialQueryTests` (E1, E1b, E1c, E2, E3, E3b, E3c, E5b index part) 21 passed, 0 failed, 0 skipped. E1b found no contact lost to culling on either seed. Committed as `830b28cf` (hook: 151 passed, 0 failed, 0 skipped).
- Run rows added before the merge: E8 (4 cases), E8b, E9 (3 cases), E10 (2 cases) and E11's airflow and chamber cases on the new R4 fixture (`RowKernelPerformanceFixtures.CapabilityVolumes`); `SpatialQueryTests` 33 passed, 0 failed, 0 skipped. Two first-run failures were test-construction errors, corrected without touching production: E8's excluded wall must be one of the source element's own colliders (admission refuses a foreign occluder), so it is a frame child collider; E8b's segments run along the stream from each sample's projection on the source plane (the line-of-sight geometry kept from `ebf5d773`), so the cubes sit at z = ±0.1. E11's guide and compliant-surface cases join after the merge, when those users count visits. Committed as `03586eb0` (hook: 151 passed, 0 failed, 0 skipped).
- Sync order traced (every query after a sync in the same tick, including after a discard or reset): per substep `AdvanceGas` (gas radii; no query) → `EvaluateChambers` (syncs first, then `Region`) → L2S sync → `RowAirflowStep` (cone box queries and casts) → sync → … → `IntegrateBodies` → sync; after the loop `EvaluateChambers` (syncs) → `EvaluateClearances` (box query, same poses). `DecodeSpatial` needs no sync of its own. E5 (`DiscardAndResetLeaveTheSameRun`, 2 cases: discards at ticks 30 and 60, each after a tick with at least two reinsertions; the same engine restarted from the admitted world) and E5b in its Run form (R1 8 × 8 after 1 s, 0 reinsertions per tick; a ball rolling 1 m/s reinserted at least once per 0.05 m; index boundary: a 5 mm nudge reinserts, 3 mm does not) pass. Both run again after the merge, when pairs come from the index; E5b's "never misses its floor pair" clause and E1b's Run form need `Pairs` at L3 and are written then.
- Affected round on the current state (after both production fixes; filter `Airflow|Chamber|Gas|Cannon|Balloon|Fan|FiniteWork|Rotary|RowKernel|SpatialQuery|CarriedState|DeviceDiscard`): 577 passed, 0 failed, 0 skipped. D4's wording now follows D2.

## Post-token integration (20 December 2026)

The coordinator passed the publish token with origin/main at `694124ba` (S6e, S6f, S6g). Steps 1–8 of the approved plan, decided by implementer under owner delegation where noted (Spec Change Log entry 5).

- **Merge.** `git merge --no-commit origin/main` once; the one conflict, `TODO.md`, kept main's S6g line and this lane's line. The merge and the integration are one hooked commit, `c8467067` (parents `26b887fb`, `694124ba`; hook Anvil 0 errors, scoped tests 151 passed, 0 failed, 0 skipped), so the tree builds at every commit.
- **S6f route fold.** S6f's per-kind `ShapeRoutes` table is established, so `SegmentCrossings`' switch is deleted and its functions are the row's `Crossings` and `SignedDistance` columns; the row's `Bounds` column now gives the tight box T and `SpatialIndex.TightBounds` reads it, so its own switch and `PlaneBounds` are deleted and the plane box is `ShapeRoutes.PlaneBox`. Post-merge build errors fixed: `SpatialQueries.PartnerBounds` named the removed `HollowSolid.IsHollow` (it now takes every finite kind's support; `ShapeGeometry` refuses the plane), and the old `PrepareBroadphase` read the old bounds delegate (deleted, as planned).
- **L3 and D10 users.** `Spatial.Pairs` replaces `PrepareBroadphase`; `_bvh`, `AddCandidatePair`, `WorkshopDynamicBvh.cs` (and its props line), `MaxLinearSpeed` and `MaxAngularSpeed` (with the law-test allowlist entry and its `InlineData` row, −1 case) are deleted. Guides query their box grown by `OriginReach` + slop; compliant force and update read the footprint prism, the update also the engaged set decoded from the S × D table each tick.
- **Tests added after the merge.** E1b's Run form, E4, E6, E7, E11's guide and compliant cases (R4 gains a guide and a bed per instance), E5b's floor-pair clause, E3's budget boundary, the AC5 guard and E12's two clauses in `RowKernelDiagnosticsTests.R2sCandidatePairsPerContactStayWithinTheReplacedEngines`.
- **Failures and fixes.** First `SpatialQueryTests` run on the merged tree: 39 passed, 2 failed, both E1b Run-form seeds refused at admission (`ColliderRadiusBelowKindFloor`: the generator drew cylinder radii from 0.04 m, below the kind's 1/16 m floor). A test-construction error, fixed by drawing from 0.07 m; production untouched; rerun 2 passed. Two compile errors in new test code (a shadowed `candidates` local; CA1861 constant arrays) fixed before any run.
- **Affected runs.** Before the guide and compliant rewrite (filter `SpatialQuery|Contact|Collision|Hollow|RowKernel|PhysicsLaw|Joint|Rope`): 1,726 passed, 0 failed, 0 skipped. After it, `SpatialQueryTests` 41 passed, 0 failed, 0 skipped; the classes that build guides or compliant surfaces (`Cannon`, `CompiledSceneBoundary`, `ComposableAnimationMapping`, `DemandSizingLifecycle`, `Motor`, `PresentationRoute`, `RetentionBoundary`, `RotaryCaptureRow`, `Trampoline`, `WireConformance`, `WorkshopObservation`, `WorkshopPhysicsLaw`, `WorkshopSimulation`, `WorkshopWire`): 1,347 passed, 0 failed, 0 skipped, as predicted.
- **AC4.** Before and after values, medians, device and the must-not-regress comparison are in the contract's AC4 evidence section: R1 candidates 2,440 → 256 and R2 39,797.65 → 2,765.17 per tick, contacts unchanged; both wall-clock comparisons pass; rotations not needed. The temporary before worktree (`esq-before`, detached at `694124ba`) was removed with `git worktree remove`, and the harness copy in the candidate tree was deleted before the round.
- **AC2.** Maintainability gate: violations 0 (metrics 0, coupling 0), PASS.
- **Docs.** Physics Core §3.3 item 2 (D12's cone owner) and §5.1 (the implemented trees, margin, reinsertion and pair rule); `deferred-work.md` (plane +Y and compliant prefilter entries resolved, D12's cone item added); engine-stories-index row 2 (Review).
- **Prediction for the full round** (written before it runs): main's 9,313 (`CuriousContraptions.tests` 8,453) plus `SpatialQueryTests`' 41 cases, minus the deleted `MaxLinearSpeed` law-test row: 9,353 (`CuriousContraptions.tests` 8,493), 0 failed, 0 skipped. E12 adds assertions to an existing case.
- **Process slips (recorded, not repeated).** Four writes differed from, or preceded, their Anvil validation: the final write of `WorkshopPhysicsEngine.Spatial.cs` dropped an unused `Contains` method after validation (lines deleted only); the E6/E7 edit changed doc wording and the tick-1 assertion to `Assert.Contains` after validation; the ignored harness scratch file was written before validation; and one affected-test log was written into `.tools` by shell redirection. One E12 diff was validated against a mistaken doc-comment ending; the exact replacement was validated again before the edit.
- **Candidate commit.** `7c52c7f1` (sole parent `c8467067`; hook Anvil 0 errors, scoped tests 151 passed, 0 failed, 0 skipped).

## Full local round on the candidate

- One pass of `.tools/engine-spatial-queries-evidence/round-candidate/verify.sh` (raw logs beside it), `CSHARP_STATIC_GATE_BINLOGS` set to its `binlogs` directory. `env.log` (Sun 20 December 09:29:15 AWST) records HEAD `7c52c7f1` before and after the round, an empty `git status` both times, SDK 10.0.403 with `wasm-tools`, and Node v26.12.1.
- `git diff --check 694124ba HEAD`: clean.
- The five compiler-log builds, nonincremental: playtest, solution and web each 0 warnings, 0 errors; `CheckStagedTests.cs` and `VerifyPolicy.cs` built. Five binlogs.
- AC2, maintainability gate: violations 0 (metrics 0, coupling 0), PASS.
- Registration check: `CuriousContraptions.tests` 650 (main 651, less the deleted `MaxLinearSpeed` row of `WorkshopPhysicsLawTests`), `E2eRunner.Tests` 97, `BundleElements.Tests` 208, `Coverage.Tests` 87, `WorkerAotGuard.Tests` 17; 0 failed, 0 skipped.
- AC3, full local round (deferral filter only), equal to the prediction:

  | Project | Passed |
  |---|---|
  | `CuriousContraptions.tests` | 8,493 |
  | `E2eRunner.Tests` | 374 |
  | `BundleElements.Tests` | 334 |
  | `Coverage.Tests` | 135 |
  | `WorkerAotGuard.Tests` | 17 |
  | **Total** | **9,353** |

  0 failed and 0 skipped in every project. This record is added in a records-only commit after the round; it changes no code, test or build input.

## Review repair (20 December 2026)

Both independent reviews of `7c52c7f1` returned Fail with no reachable gameplay defect; the coordinator's 18 rulings were repaired in one batch on the same basis (origin/main `694124ba`, no merge). Decisions are in the contract's Spec Change Log entry 6 and the findings in its Review Triage Log.

- Predictions before the affected run: every test of the affected classes passes; E2's order check holds for every finite kind; E5 matches tick for tick; E2c's reused engine equals a fresh one; E11 stays flat with receivers on the outside bodies; R2 samples ten ticks, each equal to the D3 reference.
- Affected run 1 (`SpatialQueryTests`, `RowKernelDiagnosticsTests` and the chamber, airflow, fan, cannon, gas, guide, trampoline, finite-work, carried-state, compliant, extrusion, residence, contact-work and row-kernel classes): 887 passed, 2 failed, 0 skipped. Both failures were E5's new precondition, and the precondition was right to fail: the chamber stayed `Loading` and the release returned `Unseated`, because the fixture's 0.3 m payload is 0.6 m wide, on the floor of the chamber's 0.6–0.84 m width band, so at f32 it never seats (the old E5 never checked the phase). The payload became 0.35 m (0.7 m wide, as E9 and `FiniteWorkResponseTests` use); E5 then passed both rows. This is a fixture correction, not a tolerance change. The width band is the chamber's own rule and the repair does not touch it.
- Raw AC4 outputs kept: `.tools/engine-spatial-queries-evidence/ac4-before-694124ba.txt`, `ac4-after-7c52c7f1.txt`.
- After the fixture correction, `SpatialQueryTests`, `ArchitectureDocsConsistencyTests`, `CampaignContentTests` and `WorkshopTickLoopTests` passed 62 of 62, and `Coverage.Tests` (which parses the planning docs) passed 135 of 135, all with 0 skipped. The maintainability gate reported 0 violations.
- D5 checked by search: a pose or a collider's radius changes in only three places. The tick's source read happens before the decode, `RefreshGasShapes` runs inside `AdvanceGas` before the head sync, and `IntegrateBodies` is followed by the post-integration sync. So deleting the chamber evaluation's sync and the sync before the body loads changes no query input. The receiver decode, now ahead of `Spatial.Decode`, only declares sample reaches. `BeginDecode` clears those reaches first and `Decode` reads them.
- Full-round prediction for the repaired candidate: four new cases (E2b, E2c, E2d, E3d), and E2 renamed with its two cases kept. That gives `CuriousContraptions.tests` 8,497, with `E2eRunner.Tests` 374, `BundleElements.Tests` 334, `Coverage.Tests` 135 and `WorkerAotGuard.Tests` 17 unchanged, 9,357 in all. No changed class is in the registration filter, so registration stays at 650 / 97 / 208 / 87 / 17.

### Owned-row reconciliation

The owned-row method (element specs whose spatial-query clause names this story as owner) gives 63 rows on today's tree. It also gives 63 on `e228254a`, the commit that wrote "59", so the "59" cannot be reproduced from git. The likely difference is four rows whose owner cells also name another story: EL-082:111 (ENGINE-OPTICAL takes its candidates from it), EL-089:91 and EL-103:108 (ENGINE-FIELD-FORCE) and CAT-065:111 (split by clause). On a plain reading all 63 belong to this story. Every row's status cell now reads present for the spatial-query clause, with its covering test. Stale citations of the deleted `AirflowLineClear` and `WorkshopDynamicBvh` in current planning docs now cite `SpatialQueries.SegmentCast` over `SpatialIndex`'s trees (also EL-044:145, EL-045:31 and EL-239:36, whose status stays with their owners). Dated audits, recorded proposals and rows owned by other stories that name this one as a dependency are history or someone else's row, and are left unchanged.

Tests (in `CuriousContraptions.tests/SpatialQueryTests.cs`): E2 `BoxRegionAndPointQueriesReturnExactlyTheirReference`, E3 `SegmentCastCrossingsMatchTheirReferenceInOrder`, E3b `EachShapeKindsCrossingsSitAtItsAnalyticSurfaces`, E3c `ABatchOfCastsEqualsTheSingleCastsAndAllocatesNothing`, E5b `RestingLeavesStayAndMovingLeavesAreReinserted`, E7 `ASideExitAboveTheBedReentersUnderAndADropArrivesOnTop`, E8 `AirflowPassesABoreAndStopsAtAWallButNotAtItsReceiverOrExclusions`, E8b `ANearMissWithinTheOldBandNoLongerShadowsASample`, E11 `CapabilityWorkIgnoresBodiesOutsideItsVolume`, AC5 `SpatialCandidatesComeFromTheQueryInterface`.

| Rows (file:line) | Clause | Covering test | Status |
|---|---|---|---|
| CAT-006:79, CAT-008:72, CAT-011:70, CAT-031:68, CAT-041:67, CAT-055:68 (P5) | segment cast for the beam path: ordered crossings with collider, feature, entry, exit and normal | E3, E3b | missing → present |
| CAT-012:95, CAT-021:97, CAT-032:95, CAT-036:83, CAT-038:91, CAT-040:97, CAT-043:80, CAT-044:80, CAT-045:80, CAT-046:81, CAT-047:81, CAT-056:94, CAT-059:86, CAT-068:99, CAT-072:96 (Q1) | segment cast from source to receiver (shadow, occlusion) | E3, E3b | missing → present |
| CAT-029:99 (Q1) | shadow cast to each receiver sample | E3, E3b, E3c | missing → present |
| EL-138:37, EL-143:35, EL-146:39, EL-155:72, EL-173:59, EL-174:62, EL-175:65, EL-176:72, EL-210:43, EL-212:35, EL-213:35 (R9) | ordered segment crossings for the optical path | E3, E3b | missing → present |
| EL-153:69, EL-154:68 (R9) | segment cast for each sample | E3, E3b, E3c | missing → present |
| EL-126:66, RAD-01:64, RAD-02:69, RAD-03:62, RAD-07:62, RAD-08:73, RAD-12:67, RAD-13:64, RAD-14:69, RAD-15:71, RAD-16:62, RAD-17:63 (N1); RAD-21:70 (N2); EL-129:62, RAD-09:63 | ordered crossings along the source→receiver segment | E3, E3b | missing → present |
| RAD-06:68, RAD-10:65, RAD-22:64 (N1, moving bodies) | crossings at the current pose of moving bodies | E3, E3b, E5b | missing → present |
| EL-048:86 | reception and occlusion candidates from one persistent broadphase | E2, E3, E5b | narrower → present (the collider-exact cone region stays with Story 14.0) |
| EL-082:111, EL-083:97, EL-087:108, EL-088:105 | occlusion candidates without a scene scan | E3, E3c, AC5 | missing → present |
| EL-089:91, EL-103:108 | region membership candidates (box or cylinder region) | E2, AC5 | missing → present (membership by centre of mass stays with ENGINE-FIELD-FORCE) |
| EL-090:134, EL-100:125 | airflow receivers and occluders: the cone's box query and one batched cast per source | E8, E8b, E11 | narrower → present |
| CAT-065:111 | compliant-surface sampling of the bodies in its whole-height footprint prism (D10; corrected from "bounded stroke volume" on the informed recheck, R2) | E7, E11 | spatial clause present; admission ranges and dense engagement stay narrower with their owners |

Uncovered rows: none.

### Full local round on the repaired candidate `4ad9cb46`

The candidate was committed through the normal hook (scoped run: 151 passed, 0 skipped). origin/main was still `694124ba` when the round started, so no merge was needed. Raw logs are in `.tools/engine-spatial-queries-evidence/round-repair/` (git-ignored), from `verify.sh` there.

- `env.log`: HEAD `4ad9cb46` before and after; SDK 10.0.403 with wasm-tools; Node v26.12.1; clean tracked tree.
- Compiler proof: the playtest, solution and web builds each finished with 0 warnings and 0 errors (warnings as errors). The `CheckStagedTests` and `VerifyPolicy` file builds succeeded. Binlogs are kept.
- Maintainability: 0 violations (metrics 0, coupling 0), PASS.
- Registration: `CuriousContraptions.tests` 650, `E2eRunner.Tests` 97, `BundleElements.Tests` 208, `Coverage.Tests` 87, `WorkerAotGuard.Tests` 17. Each passed with 0 skipped, as predicted.
- `git diff --check 694124ba HEAD`: clean.
- Full round, with the explicit browser deferral filter only:

  | Project | Passed |
  |---------|--------|
  | `CuriousContraptions.tests` | 8,497 |
  | `E2eRunner.Tests` | 374 |
  | `BundleElements.Tests` | 334 |
  | `Coverage.Tests` | 135 |
  | `WorkerAotGuard.Tests` | 17 |
  | **Total** | **9,357** |

  Every project had 0 failed and 0 skipped, matching the prediction. This record is in a records-only commit after the round, and it changes no code, test or build input.

## Recheck repair (20 December 2026)

The blind recheck of `4ad9cb46` passed. The informed recheck failed two records findings (R1, R2), and the blind recheck raised one nit (I3). The coordinator reversed the item-4 deletion of point containment, so `SpatialQueries.Contains` is restored and the transfer records are withdrawn (contract entry 7 and the recheck rows of its triage log).

- Predictions before the run: every E2e case passes, because each analytic point lies at least 1 mm from its surface and the bores are not material. E2's cull control equals the all-enabled-collider answer, and the disabled collider is not found.
- `SpatialQueryTests` passed 52 of 52 on the first run (45 existing plus 7 E2e cases). After the record edits, `SpatialQueryTests`, `ArchitectureDocsConsistencyTests`, `CampaignContentTests` and `WorkshopTickLoopTests` passed 69 of 69 and `Coverage.Tests` passed 135 of 135, all with 0 skipped. The maintainability gate reported 0 violations.
- Full-round prediction: `CuriousContraptions.tests` 8,504 (8,497 plus E2e's 7). The other projects stay at 374 / 334 / 135 / 17, so 9,364 in all. Registration stays at 650 / 97 / 208 / 87 / 17.

### Full local round on the recheck candidate `ef838479`

The candidate was committed through the normal hook (scoped run: 151 passed, 0 skipped). origin/main was still `694124ba`, so no merge was needed. Raw logs are in `.tools/engine-spatial-queries-evidence/round-recheck/` (git-ignored), from `verify.sh` there.

- `env.log`: HEAD `ef838479` before and after; SDK 10.0.403 with wasm-tools; Node v26.12.1; clean tracked tree.
- Compiler proof: the playtest, solution and web builds each finished with 0 warnings and 0 errors. The `CheckStagedTests` and `VerifyPolicy` file builds succeeded. Binlogs are kept.
- Maintainability: 0 violations, PASS.
- Registration: 650 / 97 / 208 / 87 / 17, each with 0 skipped, as predicted.
- `git diff --check 694124ba HEAD`: clean.
- Full round, with the explicit browser deferral filter only: `CuriousContraptions.tests` 8,504, `E2eRunner.Tests` 374, `BundleElements.Tests` 334, `Coverage.Tests` 135, `WorkerAotGuard.Tests` 17. That is **9,364** passed, with 0 failed and 0 skipped in every project, matching the prediction. This record is in a records-only commit after the round.

## Low test gaps (20 December 2026)

Both rechecks of `ef838479` passed, and the informed reviewer granted SnapshotApproval on `67996f88`. Under the 4 November repair policy, the two confirmed Low test gaps are fixed here (contract entry 8 and the triage rows).

- Prediction: E3e's warm batch of points allocates nothing and equals the points queried one at a time. The frustum's bore pair passes, because the profile gives the bore radially (outer radius less the 0.1 m wall, 0.3 m at y = 0).
- `SpatialQueryTests` passed 53 of 53 on the first run (52 plus E3e).
- Full-round prediction: `CuriousContraptions.tests` 8,505, others unchanged at 374 / 334 / 135 / 17, so 9,365 in all. Registration stays at 650 / 97 / 208 / 87 / 17.

### Full local round on the candidate `7c733194`

The candidate was committed through the normal hook. origin/main was still `694124ba`, so no merge was needed. Raw logs are in `.tools/engine-spatial-queries-evidence/round-lows/` (git-ignored), from `verify.sh` there.

- `env.log`: HEAD `7c733194` before and after; SDK 10.0.403 with wasm-tools; Node v26.12.1; clean tracked tree.
- Compiler proof: the playtest, solution and web builds each finished with 0 warnings and 0 errors. The `CheckStagedTests` and `VerifyPolicy` file builds succeeded. Binlogs are kept.
- Maintainability: 0 violations, PASS.
- Registration: 650 / 97 / 208 / 87 / 17, each with 0 skipped, as predicted.
- `git diff --check 694124ba HEAD`: clean.
- Full round, with the explicit browser deferral filter only: `CuriousContraptions.tests` 8,505, `E2eRunner.Tests` 374, `BundleElements.Tests` 334, `Coverage.Tests` 135, `WorkerAotGuard.Tests` 17. That is **9,365** passed, with 0 failed and 0 skipped in every project, matching the prediction. This record is in a records-only commit after the round.

## Publication (20 December 2026)

SnapshotApproval was granted on `479750e3` (code `7c733194`), relayed by the coordinator. It replaces the approval on `67996f88`.

- Before the push, `git ls-remote origin main` returned `694124ba24de56414207e2fd2d61cb3f69f09961`, and `git merge-base --is-ancestor 694124ba 479750e3` was true.
- At 2026-12-20T04:37:04Z, `git push origin 479750e3e7e7681cd71c78dc8ad374fd6343d8f2:refs/heads/main` reported `694124ba..479750e3`, a plain fast-forward.
- After the push (04:37:07Z), `git ls-remote origin main` returned `479750e3e7e7681cd71c78dc8ad374fd6343d8f2`.
- Remote build, Pages artifact and deployment are unverified (owner instruction of 29 October 2026). Browser qualification is pending until the post-catalogue E2E phase.
- The receipt is in the contract's publication receipt, in a documents-only commit pushed after this one.

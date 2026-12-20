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

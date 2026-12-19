# Run log: test-quality-cleanup, sub-slice C

Append-only run log of [the contract](../spec-test-quality-cleanup-c.md).

## E1 — entry and session environment (19 December 2026, implementation owner)

- Worktree `.claude/worktrees/lane-tqc-c`, branch `tqc-c`, at `7fe5f8b4` (origin/main); clean at entry.
- Toolchain (pinned): node v26.12.1; dotnet 10.0.403; `wasm-tools` 10.0.114/10.0.100; restore exit 0 (`.tools/tqc-c-evidence/session-env.log`).
- Render: `uv run --no-cache _bmad/scripts/render_skill.py` printed `_bmad/render/bmad-build-auto/lane-tqc-c-3eb114bb43e2/55d47d9df865cfebafc5/workflow.md`. Its review step is the coordinator's.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --bmad-check --project-root <root> --route Auto`: exit 0, structural findings 0; semantic conditions blind-hunter, edge-case-hunter, intent-alignment (engine tier, first pass) (`.tools/tqc-c-evidence/bmad-check.log`).
- Policy read: AGENTS.md, `docs/testing-guidance.md`, the loop protocol, the project engineering contract, both element-free guides, A's contract and run log, A's triage files, `deferred-work.md` (`#test-quality-cleanup`, `#carried-state-reachability`, `#store-paid-drive-branch`, `#substep-grant-remainder`, `#row-kernel-uncovered-cases`).

## E2 — baseline and method

- Baseline: the published A round, `CuriousContraptions.tests` 8,288, all projects 9,142 (A's receipt).
- C's 23 classes at the baseline (`.tools/tqc-c-evidence/plan-baseline-c.trx`): 404 executed, 0 failed, 0 skipped. AirflowShaftRating 18, AirflowStepLoop 7, AirflowStep 12, ColliderAdmissionMinima 47, ContactWorkKick 33, ContactWorkReleaseHook 10, ContactWorkReleaseReader 8, DriveInRestitutionGroup 4, FiniteWorkActuatorRow 48, FrictionBound 5, PushCap 12, TransmissionRow 10, ReleaseAdmission 36, RestitutionPass 23, RestitutionRun 6, RevoluteComplianceAdmission 6, RevoluteDriveAdmission 15, RollingResistance 10, RotaryCaptureRow 28, RowKernelLoadRatio 22, RowKernelRestRun 14, RowLaw 18, ShaftPaidJetAllowance 12.
- Three chunk agents edited disjoint class sets from one brief (`.tools/tqc-c-evidence/chunk-brief.md`: the rules, T0, declaration-order merits, cover preservation, the report format; no builds, no records, no B classes, no `WorkshopPhysicsLawTests.cs`): chunk 1 ContactWork and restitution (with the `:4629` and `:4652` Runs); chunk 2 FiniteWork, rotary capture, shaft-paid jet and airflow (with the `:4628` Runs); chunk 3 push cap, load ratio, rest, rolling, transmission, collider minima, revolute admission, row law, friction bound (with the `:4610` Run and the `TransmissionRowTests` box-row observable). The implementation owner made the production deletions, their dependents, the docs and records.
- Anvil: every write was validated before it was made, except chunk 2's two full-file writes (`FiniteWorkActuatorRowTests.cs`, `ShaftPaidJetAllowanceTests.cs`) and chunk 1's five small comment edits, which were validated just after (all allow).

## E3 — dispositions and T0

Lines are after C's edits unless marked. "Order cannot reach the outcome" means one dynamic body against static geometry (or uncoupled bodies), the rule restated at `epics.md:4651`.

### Engine-item dependents (implementation owner)

| Deleted or changed | Cover | Defect it caught | Same quantity |
|---|---|---|---|
| `CarriedStateRollbackTests.ResetForgetsTheKeptWarmStates`, `ResetForgetsAKeptCaptureReaction`, `ResetForgetsAKeptDeparture`; `ShaftPaidJetAllowanceTests.ClearForgetsAKeptAllowance` (chunk 2) | mechanism deleted (`Clear()`); outcome: `DeviceDiscardRetryTests.cs:462-467` | a store keeping a copy across Reset | Reset then replay matches a fresh Run on the warm store, shaft allowance, capture reactions, departure (8 cases) |
| `CarriedStateRollbackTests.AResetForgetsTheWarmStoreASlidingBallLeftOnItsBelt` (2) and its `HeldBelt` rig | as above (Conveyor rig) | a Reset keeping the live warm store | Reset forgetting the warm store, through re-admission |
| Reset phase of `ACaptureReactionLeavesNoDiscardedTickKeepsACommittedOneAndEndsAtReset` (renamed `…AndKeepsACommittedOne`) | as above (Windmill rig) | a Reset keeping the live blade impulse | — |
| Reset phase of `ShaftPaidJetAllowanceTests.AShaftPaidJet…` (chunk 2); `FiniteWorkActuatorRowTests.ResetEndsADepartureAndTheNextRunFires` and the Reset row of `ADepartureEnds…` (chunk 2) | as above (Windmill, Cannon rigs); the next Run's first request: `FiniteWorkActuatorRowTests.TheShotLeaves…` | a Reset keeping a live allowance or departure | — |
| `LedgerProvisionTests.TheNextSubstepsShareIsTheGrantLeftWhenItIsBelowGrantOverN` | behaviour removed (G_rem deleted) | — | — |
| Reused-engine halves: `WorkshopPhysicsLawCylinderTests.FreeAngularMotionComposesInWorldSpaceAndReusedEnginesReplay` (renamed `FreeAngularMotionComposesInWorldSpace`), `TwoRunsAndAResetReadmission…` (renamed `ARunAndAResetReadmission…`, its reused-engine run dropped), `DeclaredPrismaticDriveTests.AReusedEnginePreservesPassiveMotion…` (renamed `APassiveSceneCommitsItsMotionAndStaticSupportEveryTick`), `AirflowGeneralityTests.SourceAndReceiverPopulationsGrowAndReset…` (renamed `…OfEverySizeReadOnlyTheirOwnOwners`, a fresh engine per world) | behaviour removed (an engine reused across admissions is no longer a supported path) | — | — |
| `engine.Reset()` on new engines: `RevoluteDriveTests` (2), `WorkshopPhysicsEngineTests.StepWorld`, `WorkshopPhysicsLawCylinderTests.Start` (its control now on a fresh engine), `AirflowShaftRatingTests`, `RevoluteDriveAdmissionTests` | no behaviour (a new engine needs none) | — | — |

### Chunk 1 (ContactWork and restitution): 120 → 86

- ContactWorkKick 33 → 28; ContactWorkReleaseHook 10 → 1; ContactWorkReleaseReader 8 → 3; ReleaseAdmission 36 → 31; RestitutionPass 23 → 19; RestitutionRun 6 → 3; DriveInRestitutionGroup 4 → 1.

| Deleted | Cover | Defect | Same quantity |
|---|---|---|---|
| CWKick NeverSlows, NoImpulse, PairOnce, FlatBox reversed rows | each test's forward asserts (`ContactWorkKickTests.cs:217-220`, `:256-266`, `:320-328`, `:372-379`) | order | one dynamic body, one release on one store |
| CWKick TwoOwners reversed | `:718-723` | order | one dynamic body, orthogonal face normals |
| CWKick SecondCollider reversed rows and off-owner control | `:776-786`; control `:181-184` (OtherOwner row) | a release on a body the ball never touches | same owner/target match; no occurrence, store full |
| CWKick dust store's full-store control | `:488`, `:491` (APartialKick's first landing, 10 J store) | the payable test refusing a payable store | same payable test on 10 J |
| Reader rows 0.25, 0.75, not admitted, other owner | `:187-189` (Admitted), `:181-184` (ApproachBelowAdmission, OtherTarget, OtherOwner) | a slow touch, an untargeted body or another body's contact kicking | same reader rules on a Run |
| Reader Bumper Fact | `DeviceDiscardRetryTests.cs:309`, `:351` | the loader dropping the work or misreading speed or store | same Tennis-on-Bumper rig |
| Hook AReleaseRowFollows | `RestitutionPassTests.cs:215`; `ContactWorkKickTests.cs:665-666`, `:718-719`, `:779` | a release row missing from its patch, wrong contact or store | same row's friction share, store, contact |
| Hook ATargetSpeedBelowFloor (3) | `ReleaseAdmissionTests.cs:207-209` | a sub-floor target adding a row | same floor via Paid/Passive on a Run |
| Hook TheKickPassFriction (2) | `RestitutionPassTests.cs:215` (μ 0.15 → 3.1; μ 0 → 4.0) | the Kick's λ not counted in the friction bound | same bound |
| Hook LoadedCollider (true,true), (false,false), (false,true) | kept row `ContactWorkReleaseHookTests.cs:75-76`; unloaded control `ContactWorkKickTests.cs:777-779` | order; an unloaded release kicking | same rule |
| ReleaseAdmission target −1, capture −1, capacity −1; initial 1000 | the same theories' −1.4e-45 / 0 rows (`ReleaseAdmissionTests.cs:28`, `:66`, `:110`); `:124` (10.000001) | a negative or over-capacity value admitted | same refusal; the boundary row is stronger |
| `AZeroCapacityStoreIsAdmitted` | `ContactWorkKickTests.cs:442-443`; `ReleaseAdmissionTests.cs:187`, `:230` | zero capacity refused | same declarations admitted |
| RestitutionPass ABouncingRow | `RestitutionRunTests.cs:86`; `RestitutionPassTests.cs:110` | a bounce weaker or stronger than e·v | same PostBounce target on Runs |
| RestitutionPass ABoxRow (0.8, 0.2) | `DriveInRestitutionGroupTests.cs:65` (a built case, a STOP) | a box row given its whole bound again after Relax (3× cap) | same bound over passes |
| RestitutionPass ABoxRow (0, 1) control | `RestitutionPassTests.cs:110` (paddle 3.0 ± 0.03; a lost PostBounce drive bound gives about 2.952) | PostBounce drive adding nothing | same bound; the 0.048 gap exceeds the tolerance |
| RestitutionPass AKickGrips reversed (3) | `:213-221` | order | one dynamic body |
| RestitutionRun reversed (3) | `:64-66`, `:86`, `:137-140` | order | one dynamic body each |
| DriveInRG TheRestitutionCap (2) | `RestitutionPassTests.cs:110` (a cap without W_Relax holds the sphere at 2.0 m/s) | the cap omitting drive work | same cap term |
| DriveInRG drive-and-kick reversed | `:65-68` | order | `RowTable.Sort` writes the canonical order |

Changed: `AReleaseNeedsAStaticOwner` → the Run `AReleaseFiresOnlyOnItsStaticOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed` (5 rows); `TwoReleasesOnOneStoreSplitItsBalanceByDemandOverARun` → `TwoReleasesOnOneStoreSplitItsBalanceAmongTheReleasesThatClose(delayed)` (the `:4629` Run, relations replace the formula oracle); new `RestitutionPassTests.ABounceSharedThroughANonBouncingContactKeepsItsGroupsStartingEnergyAndNoMore` (the `:4652` Run, both orders); constants replaced: `LinearVelocity.MaximumSpeed`, `BitIncrement(10f)`, `TargetSpeedFloor` preconditions; `LawMaterial.Domino` → literal; `SubstepGrant(…)` → 0.25 J; `RoundingPerKilogram` → m·g·2.5 mm (Spec Change Log).

### Chunk 2 (FiniteWork, capture, shaft-paid jet, airflow): 125 → 91

- FiniteWorkActuatorRow 48 → 39; RotaryCaptureRow 28 → 24; ShaftPaidJetAllowance 12 → 4; AirflowShaftRating 18 → 16; AirflowStep 12 → 8; AirflowStepLoop 7 → 0 (file deleted).

| Deleted | Cover | Defect | Same quantity |
|---|---|---|---|
| AShotALock… | `FiniteWorkActuatorRowTests.cs:421`, `:428-429` (cross slide) | a held load refused, or the store drained | same result and 20 J store |
| Decide rows (12 built) | the 17 Run rows of `ARequestReadsTheFirstResultThatApplies` (`:158-174`); Busy `:130`, `:246-247`; GeometryUnresolved `FiniteWorkResponseTests.cs:335-336` | the wrong precedence | same results from real chamber sampling |
| ATargetBelowTheFloorDoesNoWork (6) | `:169-174` | a sub-floor target refused or paid; SpeedLimited before NoResponse | same targets and speeds |
| TwoRequestsInOneSubstep (2) | `:237-249` (shared-region theory) | a second shot in one substep; a refusal making the actuator Busy | Busy is the region's departure; a duplicate request on one actuator is refused at input |
| RequestsOutOfCanonicalOrderAreRefused | `:241`, `:246-247` | a result decided by arrival order | the canonical order at the input |
| ADepartureEnds CentreLeaves row | `:443` | held Busy by a load on its way out | same Unseated |
| TheFullChargeTest (4) | `:524`, `:528-531` (the cue Run, same four store values) | a wrong or inert full-charge margin | the request's own test |
| TheShaftPays (rated, power-limited) | `ShaftPaidJetAllowanceTests.cs:61-62`, `:142-144` | a shaft-paid jet weaker or stronger than its rating | same jet |
| TheShaftPays (3 rad/s) | `AirflowRuntimeTests.cs:228` | torque-limited payment | same allowance |
| TheAllowanceIsZeroFirst | `ShaftPaidJetAllowanceTests.cs:142`, `:151`; `FanIntegrationTests.cs:604`, `:619` | a same-substep or kept allowance; a backward shaft paying nothing | same allowance |
| Plate reversed rows (2), Disabled and Approaching reversed rows | — | order | one source, one receiver, rotor and plate each alone |
| TheResistingPartReactsIntoTheHingeBase | `RotaryCaptureRowTests.cs:391`; `RotaryAirflowRuntimeTests.cs:174` | a resisting impulse reacted onto the nozzle | same routing |
| PairScale whole-pair row | `RotaryCaptureRowTests.cs:391` | the pair scaled when its budget allows it whole | pair scale 1 |
| AShaftPaidSource rows "both 0" and the control | `AirflowShaftRatingTests.cs:142`, `:165` | — | same `Validate` |
| Transfer row 0.5 | `AirflowGeneralityTests.cs:202-203` | a wrong proportional linear clamp | same `TransferScale` on a Run |
| ACapturesRecord (3) | `RotaryCaptureRowTests.cs:290-292`, `:305-306`, `:353`, `:370-374` | driving without a payer; a bound on the wrong side; a passive rotor driven | same bound and payment |
| AirflowStepLoop: AFansJet (3), AWindmillsRecord (2), AShaftPaidFan (2) | `AirflowRuntimeTests.cs:113`, `:115`, `:139-141`, `:228`; `FanIntegrationTests.cs:544-547`, `:612-613`, `:646-647`; `RotaryCaptureRowTests.cs:54-62`, `:516`; `RotaryAirflowRuntimeTests.cs:73-75`, `:315`; `ShaftPaidJetAllowanceTests.cs:142-143` | a jet over its limit or unapplied; a capture with no or the wrong payer; a first-substep or over-P·h allowance | same momentum, payment, allowance |

Changed: `TheShotLeaves…`, the shared-region, shared-store and two-region tests and the plate Run rewritten to Runs; new `ARefusedRequestLivesOnlyForItsSubstep`; `AnUnresolvedExitSweepReadsObstructed` (a built remnant); constants replaced: `DriveLedger.DriveResidual` → target ÷ 2; `StorePayable.Inert` → an `inert` column; `ChamberDepartures.RestSeconds`/`RestSpeed` → 0.5 s and 0.01 m/s; `AirflowStep.GrantedLimit` deleted with its test.

### Chunk 3 (kernel laws and admission): 159 → 111

- PushCap 12 → 5; RowKernelLoadRatio 22 → 24; RowKernelRestRun 14 → 13; RollingResistance 10 → 4; TransmissionRow 10 → 9; ColliderAdmissionMinima 47 → 24; RevoluteComplianceAdmission 6 → 5; RevoluteDriveAdmission 15 → 14; RowLaw 18 → 9; FrictionBound 5 → 4.

| Deleted | Cover | Defect | Same quantity |
|---|---|---|---|
| PushCap ALargeErrorIsRecoveredAtThePushCap (3) | `PushCapTests.cs:71-72` | a push target uncapped or with the wrong sign | the per-tick closing on a Run (± x rows and the angular row) |
| PushCap ASmallErrorKeepsItsWholeBias | `:73` | bias below the cap withheld | the final error |
| PushCap reversed rows (4), RestRun wall-first row, Rolling reversed rows (3), Transmission unloaded-belt reversed, RowLaw spring (4) and damper (3) reversed, FrictionBound 60° reversed | — | order | one dynamic body |
| Rolling WithoutRollingResistance, OnAFlatFloor, OnThe45DegreeSeat | `RollingResistanceTests.cs:213`, `:219` (+ `:220-222`), `:204-209` | a loss with no cause; wrong radius or coefficient; Coulomb excess or gain | same assertions on the same scenes, merged |
| Collider ADeclaredColliderAtItsFloor… (22) | `ColliderAdmissionMinimaTests.cs:130-131` | the floor rule missing or off by one | the package path builds the same `PhysicsSceneDeclaration` and reaches `ColliderDeclaration.Validate` |
| Collider AnExtrusionsRemainingThickness… | `:162-163` | the thickness floor | merged |
| Compliance (400, .2, true) | `RowLawTests.cs:81`; `DriveLedgerGrantTests.cs:140` | a representable hinge spring refused | a Limited hinge's compliant row admitted and Run |
| DriveAdmission (0, 128, null) | the (6, 128, null) row; `TransmissionRowTests.cs:67`, `:107` | zero target or the 128 boundary refused | same rule on both boundaries |
| RowLaw damper target-0 row | `RowLawTests.cs:117` | a damper acting toward a phantom target (above about 12 mm/s) | v(0.5 s) |
| RowLaw AStiffDeclaredSpringTakesOneImplicitStep… | `RowLawTests.cs:74` (k = 10⁴: `peak <= released + 1e-3`) | an explicit stiff step overshooting | same amplitude bound |

Changed: the knob test gains the R = 2047 rows (the `:4610` Run) with finite, Max Speeds and Island Energy checks; the beside-wall test observes committed ticks; `TransmissionRowTests.cs:256` observes the box-row bound as A's committed work, 5.0 ± 0.5 J (defects: a per-tick bound 20 J, braking a fifth past the bound 6.0 J, the wrong side 0 J; sensitivity falls from 1 % of B's bound to that 20 % defect); constants replaced: `MaximumSpeed` → 64 and 128 (§7); push-cap formulas → `cappedAbove = 1.904e-3`; the damper formula → 4.149e-3 ± 5e-6; `-torques[1]/480f` → 5.0 J.

### Moved covers A recorded

`PushCapTests.cs:150` → `:116`; `RowKernelLoadRatioTests.cs:67-70` → `:94-97`, `:106` → `:138`, `:111` → `:143`, `:224` → `:256`, `:239` → `:271`; `RowKernelRestRunTests.cs:107-108` → `:100-101`, `:135` → `:128`, `:170` → `:163`, `:235` → `:228` (now a labelled precondition); `RollingResistanceTests.cs:240` → `:219`; `TransmissionRowTests.cs:100` → `:91`, `:184` → `:175`, `:188` → `:179`, `:259` → `:256` (now A's work); `RowLawTests.cs:84` → `:77`, `:88` → `:81`, `:127` → `:117`, `:164-165` → `:152-153`; `RestitutionRunTests.cs:98` → `:86`, `:154-155` → `:139-140`; `RestitutionPassTests.cs:151` → `:110`, `:260` → `:215`; `ContactWorkKickTests.cs:431-438` → `:487-495`, `:528` → `:644`; `RotaryCaptureRowTests.cs:384` → `:353`, `:538` → `:507`, `:546-550` → `:515-519`. `deferred-work.md` citations updated.

## E4 — build and affected classes

- `dotnet build CuriousContraptions.tests` after all edits: exit 0, no warnings (`.tools/tqc-c-evidence/build-1.log`); solution build exit 0 (`sln-build-1.log`); web build exit 0 after its restore (`web-build-2.log`).
- 28 affected classes (C's 22 remaining plus the engine-item dependents): 640 passed, 0 failed, 0 skipped (`affected-1.trx`). C's 22 classes: 288 executed (404 → 288, −116); `CarriedStateRollbackTests` 9 → 4; `LedgerProvisionTests` 2 → 1. Predicted net −122.
- Predictions against observations: every new or rewritten Run passed inside its asserted predicted bound on its first attempt (the 2047 knob rows, the second window and 45° rows, the refused request, the delayed and simultaneous releases, the shared bounce, the beside-wall Fact, A's 5.0 J, the plate Run). The plate Run printed its expiry: momentum rise 0.0997 N·s over ticks 13–19 (predicted 0.0977–0.1017), rotor 8.27 rad/s (predicted 8.27, above 5).

## E5 — searches

- No caller of the deleted members remains: `engine.Reset()`, `_bvh.Reset()`, the four stores' `Clear()`, `Settle`, the three-argument `SubstepGrant`, G_rem in code or `docs/design` (the remaining `Clear()`s are per-tick reuse of live tables).
- Deleted or renamed test names in live documents: `epics.md` updated (`:4610`, `:4623`, `:4627`-`:4630`, `:4638`, `:4643`, `:4646`, `:4649`-`:4652`); every backticked `Class.Method` in `epics.md` that C touched resolves; the remaining unresolved names there belong to other stories' historical Deletes. `test-behavioral-hygiene-inventory.md` is a historical inventory and is not changed. `deferred-work.md` history entries keep their names as history; the decision lines say what went.

## E6 — handoff round

- `git add -N` the contract and run log; `git diff --check 7fe5f8b4`: clean.
- Full local round on the working tree at `7fe5f8b4` plus C's changes (`.tools/tqc-c-evidence/full-round-1.log`; `CSHARP_STATIC_GATE_BINLOGS` provisioned to a fresh `tim-local-gate.*` directory, five compiler logs, the browser deferral filter): every build 0 warnings and 0 errors; `CuriousContraptions.tests` 8,166, E2eRunner.Tests 374, BundleElements.Tests 332, Coverage.Tests 131, WorkerAotGuard.Tests 17 = 9,020 passed, 0 failed, `Skipped: 0`. Against the baseline 8,288 / 9,142: −122 / −122, as predicted (E4).
- Maintainability gate: PASS, violations 0 (metrics 0, coupling 0), both canary PASS lines, `Coupling dependencies: contract=4673, model=4, intrusive=0` (`maintainability.log`).
- Registration check: one test file deleted (`AirflowStepLoopTests.cs`), none added or renamed; the full round's every-file-compiled guard passed.

## E7 — STOPs and disclosures for the coordinator

- Resolved STOP (coordinator decision, 19 December 2026: fix in C): the static named chamber target reading `Empty` (`epics.md:4628`, Physics Core §5.5) was refused at compile (`ChamberSceneValidation`, "Chamber names no dynamic target.") and at raw decode (`engine/gpu/PhysicsGpuAbi.Chambers.cs:142-155`), and the per-tick matcher (`PhysicsGpuAbi.MatchesTarget`) would have thrown on its first sample. All three now admit it (Spec Change Log). Prediction written before the fix: the `Extra.StaticNamed` row reads `Empty`, count 0, store 20 J and released 0 unchanged, the box at rest (within 0.06 m/s); on the unfixed tree it fails at compile. Observed red run (`.tools/tqc-c-evidence/chamber-red.log`): 1 failed of 18, `System.ArgumentException : Chamber names no dynamic target.`; green results in E8.
- Accepted as built (coordinator decision, 19 December 2026): `DriveInRestitutionGroupTests.ADriveAndAKickInOneGroupKeepTheDrivesCapAndTheLaunchsTarget` (`:4629`): a release's owner must be static (refused at admission otherwise), so no release rides a driven head.
- Kept built with reasons (no Run): `ContactWorkReleaseReaderTests` exact-boundary and cooldown tests; `ContactWorkReleaseHookTests`' loaded-collider Fact; `RestitutionPassTests.ARestitutionGroupClosesOverExactRowsButNotDeclaredRows`; `FiniteWorkActuatorRowTests.ADepartingPhaseIsNeverDecidedFromASample`, `AnUnresolvedExitSweepReadsObstructed`, `ADepartureEndsWhenItsPayloadIsRemoved` (its Rest row deleted in E9), `RestIsCountedFromTheRelease…`; `RotaryCaptureRowTests.TheDrivingPart…`, `ACaptureWhoseTargetFlipsSign…`; `AirflowStepTests`' angular Transfer row, payer reserve and capture consumers; `FrictionBoundTests` (4); `RowLawTests.ADeclaredDamperStepsImplicitlyTowardItsTarget`, `ADeclaredRowWithNoStiffnessOrDampingAppliesNoImpulse`.
- Disclosure: the `:4629` scene changed (Spec Change Log); the `:4652` Run caps outward flow, not the former inward case (no Run reads an approach mid-substep); the 2047 knob rows run both orders without comparing their outcomes (§7 Order & Replay asserts goal results, which this scene has none of beyond the asserted bounds); two scene assumptions are unproven by an existing test, two actuators on one region and a region rotated by the quaternion (1, 0, 0, 0), though both pass.
- Consequence: with G_rem deleted, a grant lane cannot run dry within a tick; `#law-harness-supply-per-tick` (b)'s spent-lane reasoning is that slice's to revisit.

## E8 — static named chamber target (coordinator decision, 19 December 2026; uncommitted on top of 529d2a45)

- Red: `FiniteWorkActuatorRowTests.ARequestReadsTheFirstResultThatApplies` with the new `Extra.StaticNamed` row, unfixed tree: 17 passed, 1 failed, `System.ArgumentException : Chamber names no dynamic target.` (`.tools/tqc-c-evidence/chamber-red.log`), the compile layer, as predicted.
- Fix: `ChamberSceneValidation` (motion test removed), `PhysicsGpuAbi.ChamberTarget` (target slot no longer checked dynamic), `PhysicsGpuAbi.MatchesTarget` (pure membership: kind, slot shape, body range); `IndependentResidenceGuideTests.AssertRawChamberTargets`: the all-dynamic-with-a-slot row now refuses as a malformed target set, a static named body other than the frame decodes, and naming the frame itself refuses (the existing `Targets.Body == Frame` rule).
- Affected build: exit 0, 0 warnings (`chamber-build-3.log`). Affected classes (FiniteWorkActuator, IndependentResidenceGuide, Cannon, Chamber, ContactWork, Capture, Residence, Sensor, Trigger, Guide): first green attempt 505 passed, 1 failed (the guide test's acceptance row first named the frame, which `ChamberRegionDeclaration.Validate` refuses; the row was corrected to another static body, not a production change); then 506 passed, 0 failed, 0 skipped (`chamber-affected-2.trx`). The `Extra.StaticNamed` row read `Empty`, count 0, the store unchanged, the box at rest, matching the prediction.

## E9 — review round 1 repair (19 December 2026; one batch with E8, amended onto 529d2a45)

- Method: three chunk implementers on disjoint files (Step callers and reuse; order rows, kick and capture; tolerances, RowLaw and FWAR), the records and production edits by the owner. Each chunk built with an isolated `--artifacts-path` as a compile check only: under that layout every test fails at fixture start-up, because `WorkerHostStartupTests.AnimationHost` resolves the worker from the default bin layout, so all tests were run once centrally on the default layout.
- Findings and dispositions: the contract's Review Triage Log; decisions in its Spec Change Log.
- Deletions and covers: `WorkshopPhysicsLawHollowTests.ARotatedCapRemainsSupportedAfterEngineResetAndOnAFreshEngine` (support: `ACylinderRemainsAtRestOnTheFlatTorusEnd(Hz120, false, 17)`, the same scene; the authored state after a Run: `DeclaredPrismaticDriveTests.AColdDeviceStartsTheFirstRealBallAndResetReplaysItsFirstTick`); the Rest row of `FiniteWorkActuatorRowTests.ADepartureEndsByItsPayloadsRemovalOrRest`, now `ADepartureEndsWhenItsPayloadIsRemoved` (rest ending the departure: the joint-held rows of `AGuidedPayloadLeavesAndAJointHeldPayloadKeepsTheStoreAndFiresAgainAfterItsRest`; one substep short of rest: `RestIsCountedFromTheReleaseAndRestartsWhenThePayloadMoves`); `RowDebitTests`' spent-lane row (its case unreachable, coordinator decision). Renamed: `WorkshopPhysicsLawRestitutionTests.BouncingTumblingAndFallingBodiesKeepTheirMotionAndSupport`, `WorkshopPhysicsLawRecoveryTests.ADeeplyPenetratingSphereRecoversAndSettles`, `WorkshopPhysicsLawCylinderTests.AMixedSceneDescendsRotatesAndStaysSupported`, `RowDebitTests.AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge`.
- Added: reverse rows in `DriveInRestitutionGroupTests` (+1), `ContactWorkKickTests` (+3), `RotaryCaptureRowTests` (+4, the approaching nozzle and both cart rigs); `FiniteWorkActuatorRowTests.ADepartingRegionReadsBusyBeforeItsUnresolvedSeat`.
- Production: `ChamberRegionRead.Validate` follows Physics Core §5.5 (Spec Change Log). First whole-project run (`r1-tests.log`): 8,160 passed, 14 failed, 0 skipped. 13 failures were the static-gate classes, which need `CSHARP_STATIC_GATE_BINLOGS` (not provisioned in that run). The 14th was the new Run, `Invalid committed chamber region state.` at tick 54, as its implementer predicted from the read model. After the fix, the chamber classes (FiniteWorkActuator, Chamber, Cannon, WorkshopWire, IndependentResidenceGuide) passed 376 of 376 (`r2-chamber.trx`).
- Predictions against observations:
  - Every restored reverse row passed with its forward row's assertions.
  - TwoWorks: its relations held.
  - ShaftPaid: the observed values fall inside the widened bands.
  - Load ratio: every point speed under the 34.2 m/s bound.
  - RowLaw damper: within [0.5, 1] m/s (2/3 predicted).
  - Paddle: within 3.0 ± 0.024 m/s.
  - Edge landing: within the envelope.
  - New FWAR Run: Busy at tick 54, Departing with occupancy 0 and the box departing; Obstructed with phase GeometryUnresolved at tick 73; the store at 20 J.
  - All on the first central run, apart from the read-model throw named above.
- Citation moves since 529d2a45:
  - `RestitutionPassTests.cs:110` → `:114`;
  - `DriveInRestitutionGroupTests.cs:65` → `:90`;
  - `ShaftPaidJetAllowanceTests.cs:142` → `:146`, `:142-143` → `:146-147`;
  - `RotaryCaptureRowTests.cs:391` → `:407`, `:290-292` → `:292-294`, `:516` → `:545`, `:384` → `:393`;
  - `ContactWorkKickTests.cs:217-220` → `:212-215`, `:777-779` → `:795-797`, `:442-443` → `:437-438`, `:431-438` → `:482-490`;
  - `:665-666` and `:528` → replaced by the relations at `:680-682`.

  The E3 rows above keep the citations of 529d2a45.
- Full local round on the tree amended onto 529d2a45 (`.tools/tqc-c-evidence/full-round-2.log`; `CSHARP_STATIC_GATE_BINLOGS` provisioned to a fresh `tim-local-gate.*` directory, five compiler logs, the browser deferral filter):
  - every build 0 warnings and 0 errors;
  - CuriousContraptions.tests 8,174, E2eRunner.Tests 374, BundleElements.Tests 332, Coverage.Tests 131, WorkerAotGuard.Tests 17 = 9,028 passed, 0 failed, `Skipped: 0`;
  - against 529d2a45 (8,166 / 9,020): +8 / +8, as predicted (+1 static named row, −1 Hollow, +1 DriveIn, +3 ContactWorkKick, +4 RotaryCapture; FiniteWork's −2 theory rows +1 Fact +1 Run net 0);
  - against the baseline 8,288 / 9,142: −114 / −114.
- Maintainability gate: PASS, violations 0, both canary PASS lines, `Coupling dependencies: contract=4673, model=4, intrusive=0` (`maintainability-2.log`). `git diff --check`: clean.

## E10 — coordinator rulings and review round 2 (19 December 2026; amended onto 46a9a59a)

- Difference from the tree full round 2 tested (46a9a59a): comments and records, plus two test changes. No production line changes.
  - Comments: the coordinator-exception labels in `DriveInRestitutionGroupTests` (rewritten from its "Built, not a Run" line) and `FrictionBoundTests`; `RotaryCaptureRowTests`' class summary.
  - Records: the contract's Spec Change Log (rulings 1 and 2, the conversion, the launch bounds) and Review Triage Log (round 2); `epics.md:4624` names the new Run; `deferred-work.md:657`, `:659` citation moves (`RotaryCaptureRowTests.cs:362` → `:336`, `:536` → `:510`, `:544-548` → `:518-522`).
  - Test change 1, review round 2's new defect: the unfailable clamp checks of `WorkshopPhysicsLawRestitutionTests.BouncingTumblingAndFallingBodiesKeepTheirMotionAndSupport` and `WorkshopPhysicsLawCylinderTests.AMixedSceneDescendsRotatesAndStaysSupported` become per-scene launch bounds (35.4 m/s and 96.4 rad/s; 36.2 m/s and 104.3 rad/s). Predicted: both pass, since neither scene can reach its energy maximum, let alone halfway to the clamp.
  - Test change 2, ruling 2's condition: `RotaryCaptureRowTests.TheDrivingPartReactsOnTheNozzleInTheNextSubstep` and its `Solve` helper are deleted, with `ACartMountedSourcesRecoilStartsOneSubstepAfterItsJet` (two rows) added; the covers for its other clauses are in the Spec Change Log. Predicted: 12.5 mN·s within ±2 mN·s in both orders; −1 + 2 = +1 case.
- Zero-lane search (ruling 1): `zero-lane` and `Delivers` across the contract, this log, `deferred-work.md`, `TODO.md`, `sprint-status.yaml`, `epics.md`, `docs/design` and the commit message; no line says the case is deleted, so none changed.
- `#kernel-branch-reachability` exists only on lane B (`5f51697e`); C cites it and lists its two items in the Spec Change Log for the coordinator to append at merge.
- Affected run (`r3-build.log`, `r3-affected.log`, `r3-affected.trx`): the tests project built with `-warnaserror`, 0 warnings, 0 errors; Restitution, Cylinder, RotaryCapture, DriveInRestitutionGroup and FrictionBound classes 293 passed, 0 failed, `Skipped: 0`. Expected whole-suite counts: 8,175 / 9,029 (+1). No new full round (coordinator instruction): the full round runs on the merged SHA when C holds the publish token.

## E11 — merge with main 53b8c194 at the publication token (19 December 2026)

- One merge commit of `origin/main` (`53b8c194`: `50452205` law-harness-supply-per-tick, `e1a1d23f` basketball-seam-flush, `b35501d5` tqc-B and their receipts) into `e3509aaf`, made with `git merge --no-ff --no-commit` and committed through the hook; no rebase, no force.
- Conflicts and resolutions:
  - `WorkshopPhysicsLawTests.cs`: C's `Step(ticks, observe, supplied, prepare)` (a new engine per Run, `prepare` before the first tick) around main's per-tick composition (`Held(supplied)`, `Inputs(source, held)` each tick); one summary for both. Main's new contact-node test lost its `engine.Reset()` (C deletes the engine's `Reset`).
  - `ContactObservationsTests.cs`, `KernelPostconditionTests.cs`: B's side whole (C changed no case in either; `git diff origin/main` empty for both).
  - `RevoluteDriveTests.cs`: main's `Inputs(closed)` call without `engine.Reset()`.
  - B's surviving `engine: engine` call sites take C's `prepare`: `SubstepPassesTests`, `StackedContactSolveTests`, `StoppedSolveTests`, `RedundantRowFitTests` (two).
  - `TODO.md`, `sprint-status.yaml`: main's text, with C's line at the token; `engine-drive-source-settlement` no longer takes item (b), which C settled.
  - `epics.md`: B's ring and edge-landing lines, C's push-cap line.
  - `deferred-work.md`: main's sub-slice A/B/C lines with C's merge note; C's settled (b) with main's composition fix line; `#engine-drive-source-settlement`'s (b) recorded as settled by C.
- Queued work folded in (coordinator, review round 2 Lows and the target-flip ruling):
  - `RotaryCaptureRowTests.ACartsRecoilEndsWhenItsJetNoLongerReachesTheRotor`, both orders (+2 cases; the coordinator expected +1, the cart Runs run both orders): `CartRecoil` gains `from` and `jet`. Readings (`m2-affected.trx`): recoil to tick 130 −0.217 N·s (precondition < −0.1); ticks 130 to 180 0 N·s; no-jet control 0 N·s; both orders.
  - `ACaptureWhoseTargetFlipsSignAtItsCapIsSolvedOnItsNewSide` labelled reached but not observable; the missing observation is an island-discard report on the solver diagnostics read (`SolverDiagnostics.cs:5-6` has none).
  - C's three exceptions appended to `deferred-work.md#kernel-branch-reachability`; the anchor exists once (`deferred-work.md:297`) and its citations (`FrictionBoundTests.cs:97`, `RotaryCaptureRowTests.cs:615`, `RowAssemblyTests.cs:264`, `DriveInRestitutionGroupTests.cs:29`, `deferred-work.md:615`, the B and C contracts and run logs) name that file or sit in it.
  - The contract's Spec Change Log "unobservable in play today" line corrected; three Spec Change Log entries and triage rows L1, L2, R3; `epics.md:4624` names the new Run.
- Pre-commit checks: tests project built with `-warnaserror` after the conflicts (`m1-build.log`) and after the queued work (`m2-build.log`), 0 warnings, 0 errors; the merge-affected classes (RotaryCapture, SubstepPasses, StackedContactSolve, StoppedSolve, RedundantRowFit, ContactObservations, KernelPostcondition, RevoluteDrive, WorkshopPhysicsLaw) 265 passed, 0 failed, `Skipped: 0` (`m2-affected.log`, `m2-affected.trx`). No conflict marker remains.
- Prediction for the full round on the merged SHA: C's tree is the baseline 8,288 − 113 (`e3509aaf`, 8,175) + 2 = −111; main is 8,269 / 9,123, and main and C changed no common case (the shared files' case lines differ only in B's files, which C's cases did not touch), so 8,158 / 9,012 passed, 0 failed, `Skipped: 0`.
- Full round on the merge commit `01306531` (`full-round-3.log`; compiler proof logs `playtest`, `solution`, `web`, `check-staged-tests` and `verify-policy` binlogs in `$TMPDIR/tim-local-gate.D6O6bE`): the three solution and web builds 0 warnings, 0 errors; `CuriousContraptions.tests` 8,158, `E2eRunner.Tests` 374, `BundleElements.Tests` 332, `Coverage.Tests` 131, `WorkerAotGuard.Tests` 17: 9,012 passed, 0 failed, `Skipped: 0`, as predicted. `git diff --check origin/main` then found one line of trailing whitespace in this log (E9's blank line, from `e3509aaf`); the merge commit was amended through the hook to remove it and to record this result, so the final merge commit's tree differs from the tested tree only in this run log, which no test reads.

## E12 — triage R4: the resumption Run (19 December 2026; one commit on e33cd068)

- Blind review of `e33cd068` (coordinator): `ACartsRecoilEndsWhenItsJetNoLongerReachesTheRotor` cannot fail; past the jet's reach the capture has no branches, so nothing is pushed whatever is recorded. Deleted (−2) with `CartRecoil`'s `from` and `jet`; `AResumedJetsRecoilStartsOneSubstepAfterIt` added (+2, both orders); net 0.
- Rig: the one-tick rig held at 0 rad/s, its jet fed through a supply route from a 100 W, 1000 J source on a static battery, held on for ticks 1-10, off for 11-15, on from 16, each tick composed through `world.Inputs` with that held source enable. `CartRig` split from `CartRecoil`; `LawScene.ElectricalAirflow` gains an optional power rating.
- Probes on the way (`r4-probe.log`, `r4-probe.trx`): with the jet rated at the 10 W it delivers (2 N × 5 m/s), from a source on the cart or on a static battery, held or not, the cart gained no momentum and the source debited nothing in any tick. `ApplyCaptureReaction` gives the pair only what the payer has beyond the captures' offers, and the capture's offer (allocation × flow speed, 10 W × h) is the electrical lane's whole substep grant (power rating × h), so the pair's budget is 0. Reported to the coordinator as an engine finding: an exactly rated electrically fed jet gets no reaction from a capture. The Run rates the jet 20 W.
- Readings (`r4-affected.trx`), the same in both orders: tick 1 −12.5 mN·s; ticks 2-10 −16.7 mN·s each; ticks 11-15 0 (with the jet off no branch drives, so the last record pushes nothing in tick 11 either; the Run's comment says so and its precondition spans ticks 11-15); tick 16 −12.496 mN·s, inside 12.5 ± 2 (a kept record gives 16.7).
- Records: the contract's Spec Change Log (the no-blade line corrected, the L1 entry marked replaced, a new R4 entry), triage row R4, `epics.md:4624`; `deferred-work.md` citations `RotaryCaptureRowTests.cs:336` → `:338`, `:510` → `:573`, `:518`-`:522` → `:581`-`:585` (stale since the merge).
- Checks before the commit: tests project built with `-warnaserror`, 0 warnings, 0 errors (`r4-build.log`); RotaryCapture, AirflowSupplyIntegration, DriveRequestSplit and WorkshopPhysicsLaw classes 169 passed, 0 failed, `Skipped: 0` (`r4-affected.log`, `r4-affected.trx`). Predicted full round on the commit: 8,158 / 9,012 (net 0).
- Anvil: every write was validated before it was made except one probe edit (the debit read's owner, since removed), validated just after (allow).

## E13 — full round, SnapshotApproval and publication (19 December 2026)

- Full round on `aac45b0c` (`full-round-4.log`; compiler proof binlogs in `$TMPDIR/tim-local-gate.LNjefH`): the three solution and web builds 0 warnings, 0 errors; `CuriousContraptions.tests` 8,158, `E2eRunner.Tests` 374, `BundleElements.Tests` 332, `Coverage.Tests` 131, `WorkerAotGuard.Tests` 17: 9,012 passed, 0 failed, `Skipped: 0`, as predicted. Maintainability gate PASS, 0 violations, both canaries (`maintainability-5.log`); `git diff --check origin/main` clean (`diff-check-r4.log`). Hook 151/151 (`commit-r4.log`).
- SnapshotApproval: Pass on `aac45b0c` (coordinator), both reviewers' findings closed, no blockers.
- Publication: `git ls-remote origin refs/heads/main` returned `53b8c194367b9a36c8bb45791820629b67d3e827`; `git push origin aac45b0cf478a4249c09ac1ce0a1284dacc3322c:refs/heads/main` fast-forwarded `53b8c194..aac45b0c` (exit 0, `push-1.log`); `git ls-remote` then returned `aac45b0cf478a4249c09ac1ce0a1284dacc3322c`. Remote CI, Pages artifact and deployment unverified (owner, 29 October).
- Receipt commit (records only): the contract's status and receipt, this entry, `sprint-status.yaml` (C done), `TODO.md` (C published; next to publish the `basketball-seam-flush` follow-up, then `engine-drive-source-settlement`, then sub-slice D), `deferred-work.md` (C's line done; the new engine entry `#capture-reaction-exact-rating`, linked from `#engine-drive-source-settlement`).

# S6g mechanical kind tables run log

## E1 Entry and baselines (20 December 2026)

- Implementation owner: agent `af5ec64e42c5d67d4`, launched without isolation in the worktree `lane-basketball-seam-flush`, branch `s6g`, created from `origin/main` `cf3b862ba319da45eaa0f750c240854e3a2b0cfe`. Pinned toolchain `~/.local/share/tim-toolchain` (SDK 10.0.403, `wasm-tools` 10.0.114/10.0.100, Node v26.12.1; `.tools/s6g-evidence/env-check.log`).
- Baseline full round (EL-223's publication, round 5 on the same tree content): 9,056 tests, `CuriousContraptions.tests` 8,196, 0 failed, 0 skipped.
- AC1 baseline: CA1502 at 12 over the whole solution, nonincremental, separate artifacts path (`.tools/s6g-evidence/cc12/baseline-*`): 330 entries.
- AC5 baseline: the scratch harness `.tools/s6g-evidence/ac5/MechanicalKindPerf.cs` (never committed; compiled into the test project only through `bench.targets`) on an unmodified `git archive` of `cf3b862b`. Five runs, each printing a run median: engine ns/tick 513,216.0, 555,472.8, 484,790.2, 465,742.7, 529,641.8; `MatchesTarget` ns/call 27.72, 26.40, 24.75, 24.69, 26.77; load averages 24.13/24.95/17.36. The first plan bounded AC5 by the slowest run medians, 555,472.8 ns/tick and 27.72 ns/call; after review AC5 is a recorded, non-gating paired measurement (contract D10). Every run read the same jet work `[26.56, 26.56, 22.68]` over 3,240 ticks.
- G6 baseline: the three closing-inventory queries verbatim (`.tools/s6g-evidence/g6/scan.sh`), grouped by `group.mjs` (the procedure's rule) into `baseline-grouped.txt`: 48 grouped sites of the five S6g enums (`CoordinateKind` 19, `MechanicalValueSource` 13, `ContinuousWorkInputKind` 8, `BodyTargetKind` 6, `TargetSelectorKind` 2) and two airflow descriptor-type switches (`AirflowDomain.Input`, `WorkshopPhysicsCompiler.CompileInput`).
- The undefined-value site list was written into the contract from `cf3b862b` before any production edit.

## E2 Implementation

- Tables, each keyed by its enum with one Add-initialised row per value (a duplicate throws at type initialisation):
  - Abstractions (`MechanicalKindRoutes.cs`, public because Abstractions grants no `InternalsVisibleTo`): `CoordinateKinds`, `ContinuousWorkInputs`, `BodyTargets`, `TargetSelectors` (dense) and `MechanicalValueSources` (frozen). `DenseRoutes.cs` and its `.uid` are byte-identical to S6e's `c537672f` copy.
  - Bundle: `PackageCoordinates` (new file), `AirflowDomain.InputRoutes`, `MechanicalValueDomain.Ranges`.
  - Engine (existing classes, so `RuntimeSources.props` is unchanged): `WorkshopPhysicsCompiler.CompiledCoordinates` and `.CompiledAirflowInputs`, `AirflowSceneValidation.InputAdmission`, `PhysicsGpuAbi.CoordinateSlots` and `.AirflowInputSlots`, `WorkshopCompiledScene.JointOwners`.
  - Simulation: `WorkshopPhysicsEngine.CoordinateBindings` and `.AirflowPayers` (dense; static lambdas, no allocation per call).
- Deleted legacy: every switch, ternary, if/else ladder and per-value comparison on the five enums listed in the contract's Code Map; the airflow descriptor-type switches in `AirflowDomain.Input` and `WorkshopPhysicsCompiler.CompileInput` (each descriptor now declares its kind, D3); `SliderTravel`'s `Source == Product` recheck (D8: `TryRange`'s product row admits only watts, so a product in metres is already refused). Kept single-member references are listed in the contract with their reasons.
- Unreachable miss arms kept as each lookup's required else, with their messages, and documented at the site: `DecodeCoordinate` (behind `ObservationEnum<CoordinateKind>`), `PhysicsGpuAbi.CoordinateSlotRow` (behind the admission tag check), `WorkshopCompiledScene.OwnsJoint` (behind `ConstraintCoordinateReference.Validate`) and `AirflowSceneValidation.Input` (behind `AirflowSourceDeclaration.Validate`).
- AC1 repair after the first candidate measurement (E4): the shared plain-field rule of `ValidRatio`, `ValidCloseSeconds` and `ValidTravel` moved into `MechanicalValueDomain.PlainBuildOnly` (with `NonZeroFinite` and `NonZeroRange`); `ScalarRange`'s parameter lookup moved into `OrderedReal`; the hinge-drive key match in `RunControlBindings.Lanes` and `DeclaredPhysics.RunControls` reads `MechanicalValueSources.ReadsPlainParameter(value, key)`. Each call keeps its own product check and unit, so admission is unchanged.
- Anvil slips: (1) one edit to the scratch AC5 harness (never committed; a part id corrected from `receiver` to `basket`) was written before its Anvil validation, which was run immediately afterwards and allowed; (2) the compile fix in `MechanicalKindRouteTests.Selected` was validated as a one-line diff with wrong hunk line numbers and then written with the `Compile(...)` call split across two lines, so the written text differed from the validated text in layout (same tokens). Every other production, test and record write was validated on its exact text first.
- Decisions D1 to D11 are in the contract, each "Decided 20 December 2026 by implementer under owner delegation". STOPs: none. The scope fits the delegation: no acceptance cut, no element-free violation (the tables key only generic enums), no conflict with `docs/design`.

## E3 Tests

- `CuriousContraptions.tests/MechanicalKindRouteTests.cs` (staged with `git add`): 76 cases, as the contract plans (guard 1, G1 2, G2 3, G3 6, G4 40, G5 24). First scoped run on the first normal build: 76 passed, 0 failed, 0 skipped (`.tools/s6g-evidence/scoped-1.log`).
- After the AC1 repair, a normal rebuild of the test project and the affected classes (`MechanicalKindRouteTests`, `BundleValidator*`, `Clutch*`, `Conveyor*`, `DrivenSurface*`, `WoundSpring*`, `MechanicalProduct*`, `RunControl*`, `*Transmission*`): 432 passed, 0 failed, 0 skipped. The timing harness class was absent from this build.
- Pre-commit audit fixes: G2 now asserts the payer per mode (the store count, positive for a store input and 0 otherwise; the store's fall; the payer battery's fall, battery 3 for electrical and the Motor's battery 5 for shaft), where it had read a battery absent from two of the scenes; G5 now pins the exact `ArgumentException` type (every listed site threw exactly that type at `cf3b862b`, checked with `git grep` on the baseline). `SelectTarget` returned `default` for an undefined selector at the baseline, as it does now. Rerun: 76 passed, 0 failed, 0 skipped.

## E4 AC1 after-measurement

- First candidate measurement: five members regressed (`ValidTravel` 13 → 14, `ValidRatio` 14 → 15, `ScalarRange` 15 → 16, `ValidCloseSeconds` ≤ 12 → 13, `DeclaredPhysics.RunControls` ≤ 12 → 13). Repaired as in E2.
- Final candidate measurement (same command, nonincremental, `.tools/s6g-evidence/cc12/candidate-*`): 324 entries. Every changed member that reports in either measurement, before → after: `AirflowValues.Validate` (`ContinuousWorkInput`) 21 → ≤ 12; `MechanicalContractValues.Evaluate` 13 → ≤ 12; `DrivenSurfaceValidation.ValidTravel` 13 → ≤ 12; `MechanicalTransmissionValidation.ValidRatio` 14 → ≤ 12; `MechanicalValueDomain.ScalarRange` 15 → ≤ 12; `MechanicalValueDomain.SliderTravel` 14 → 13; `AirflowSceneValidation.Input` 14 → ≤ 12; `PhysicsGpuAbi.ReadMechanicalTransmission` 15 → 13. Every other reported entry is unchanged in value; no added member reports. AC1 met.
- A changed member that reports in neither measurement has a complexity of 12 or less both before and after; CA1502 at 12 does not measure it.

## E5 AC5 after-measurement

- The candidate's harness build, then five interleaved pairs (candidate run, then baseline run from the unmodified archive), load averages 11.23/8.17/7.94 at the start and 6.38/7.30/7.62 at the end (`.tools/s6g-evidence/ac5/candidate-*`, `interleaved-baseline-*`).
- **Corrected after review (informed F1).** This entry first transposed the candidate and baseline figures of runs 1 to 4 and drew the wrong conclusion from them. Attribution is now taken from each log's `Test run for` DLL path (`lane-basketball-seam-flush` is the candidate, `s6g-base-tree` the baseline), not from console order.
- Candidate run medians (first candidate `342f10ca`'s tree): engine ns/tick 482,271.7, 397,440.0, 393,941.7, 396,556.2, 384,577.8 (median 396,556.2); match ns/call 32.02, 32.68, 32.60, 32.57, 32.62 (median 32.60). Interleaved baseline run medians: engine 380,622.5, 578,808.5, 458,792.5, 458,531.5, 556,685.5 (median 458,792.5); match 24.06, 24.10, 24.93, 24.26, 24.29 (median 24.26).
- Reading: per tick the candidate was about 13.6% lower, inside the run-to-run spread (both trees' run medians span about 380,000 to 580,000 ns/tick). Per `MatchesTarget` call it was about 34% slower, and the run ranges did not overlap: a real per-call regression, from up to four dense lookups per call (`TryDecodeTargetKind`, `HasTargetSlotShape` and `ReadTargetMembership` each reading `Named`, and `Contains` reading the row again). It is fixed and re-measured in E8. The jet work read `[26.56, 26.56, 22.68]` in every candidate and baseline run.

## E6 G6 closing inventory on the candidate

- The same queries and grouping on the candidate (`.tools/s6g-evidence/g6/candidate-*`): 0 grouped sites of the five S6g enums remain (48 at baseline, each now a table lookup); both airflow descriptor-type switches are gone. The remaining type-scan groups that name an owned area are the supply-target descriptor switches `SupplyBundleValidation.cs:93` and `WorkshopSupplyCompiler.cs:92`, owned by S6e (contract D5).
- The S6g enums and their route tests: `CoordinateKind` (`EveryCoordinateKindResolvesRoundTripsAndBinds`), `ContinuousWorkInputKind` (`EveryContinuousWorkInputPaysItsOwnSource`), `BodyTargetKind` (`AContactTriggerAdmitsItsTargetKinds`), `TargetSelectorKind` (`EverySelectorSelectsItsBodies`), `MechanicalValueSource` (`EveryValueSourceIsAdmittedByItsReaders`); all five through `EveryMechanicalKindHasExactlyOneRowInEveryTable` and `UndefinedValuesAreRefusedAtEverySite`.
- This run is against `cf3b862b` plus S6g, without S6e and S6f (coordinator direction). The remaining groups of other enums (supply, port and control kinds for S6e; shape kinds for S6f; S6c's and S6d's published classifications; lifecycle and state exclusions) are classified, and S6e's and S6f's route tests listed, when G6 is re-run on the merged tree at the publication token (contract M4). Until then the S6-wide part of AC4 is pending.

## E7 Handoff verification

- One pass of `.tools/s6g-evidence/round/verify.sh` (raw logs beside it), on HEAD `cf3b862b` with the candidate working tree (`env.log` records HEAD, the toolchain and `git status`), `CSHARP_STATIC_GATE_BINLOGS` set to `.tools/s6g-evidence/round/binlogs`.
- `git diff --check cf3b862b` after `git add -N` on the new files: clean.
- The five compiler-log builds of the local test authority (playtest, solution, web, `CheckStagedTests.cs`, `VerifyPolicy.cs`), nonincremental: all succeeded, 0 warnings, 0 errors; five binlogs.
- AC2, maintainability gate: violations 0 (metrics 0, coupling 0), PASS.
- Registration check (a test file is added): `CuriousContraptions.tests` 651, `E2eRunner.Tests` 97, `BundleElements.Tests` 208, `Coverage.Tests` 87, `WorkerAotGuard.Tests` 17; 0 failed, 0 skipped.
- AC3, full local round (deferral filter only): `CuriousContraptions.tests` 8,272, `E2eRunner.Tests` 374, `BundleElements.Tests` 334, `Coverage.Tests` 135, `WorkerAotGuard.Tests` 17; 9,132 in all, 0 failed, 0 skipped in every project. That is the baseline 9,056 (8,196) plus the 76 planned cases, as predicted.
- The candidate commit goes through the normal pre-commit hook.
- Round-to-commit tie (recorded after review): `env.log` (Sun 20 December 05:54:22 AWST) shows HEAD `cf3b862b` with the 46-path working tree, the same 46 paths that `342f10ca` commits (`git show --stat`: 46 files changed); the reviewers found every committed file's modification time earlier than 05:54:22; the hook's Anvil scan on the commit ran over 40 of those files (the source files it scans) and its scoped tests passed 151, 0 failed, 0 skipped.

## E8 Review repairs (Part A, 20 December 2026)

Both independent reviews of `342f10ca` returned Fail with no behaviour regression found. The coordinator's rulings, each repaired on the candidate:

- **F1 per-call regression.** `BodyTargetRoute` gained `Contains(named, body, payload)`, reading its own `Named` and `RequiresCaptureTarget` columns; `BodyTargetSet.Contains` delegates to it after one lookup. In the ABI, `TryDecodeTarget` returns the kind and its row in one lookup, and `HasTargetSlotShape`, `NamesAdmittedBody`, `AdmitsTargetShape`, `ReadTargetMembership`, `ChamberTarget`, `ValidateTriggerDeclaration` (which now returns the row) and `ReadQualifyingImpact` take the row. `MatchesTarget` does one dense lookup per call. The static `BodyTargets.AdmittedByContactTrigger(kind)` lost its last caller and was deleted. Refusal messages and their order are unchanged.
- **F1 re-measurement.** Harness build of the repaired tree, then five interleaved pairs (candidate run, then the baseline archive), each log's attribution read from its `Test run for` DLL path; load averages 15.01/11.21/10.45 at the start and 7.57/9.77/9.97 at the end (`.tools/s6g-evidence/ac5/r2-*`). Debug build.
  - Candidate run medians: match ns/call 22.57, 22.24, 22.11, 22.77, 22.58 (median 22.57); engine ns/tick 565,958.0, 468,860.7, 551,064.5, 479,821.3, 469,230.8 (median 479,821.3).
  - Baseline run medians: match ns/call 24.59, 24.15, 24.19, 24.31, 24.35 (median 24.31); engine ns/tick 504,300.8, 474,087.0, 512,640.8, 548,400.5, 519,815.3 (median 512,640.8).
  - Reading: per call the candidate is about 7% faster than the baseline, and the run ranges do not overlap (22.11 to 22.77 against 24.15 to 24.59); per tick it is about 6% lower, inside the spread. The jet work read `[26.56, 26.56, 22.68]` over 3,240 ticks in all ten runs. The regression is gone, so no `ENGINE-TICK-ALLOCATION` deferred entry is needed. After the runs the test project was rebuilt normally, without the harness.
- **M1 carried product.** `PlainBuildOnly` refuses any value carrying a product, and `ValidRatio` and `ValidCloseSeconds` no longer check it outside (this supersedes E2's "each call keeps its own product check"). A conveyor travel that is a constant or a parameter carrying a product was admitted and then threw at compile; it is now refused on `.TravelPerRadian` (`APlainTravelCarryingAProductIsRefused`, 2 cases).
- **M2, L2 guard walk.** `Resolves` walks all 256 byte values of each enum through each table's production lookup and asserts that a value has a row exactly when it is a defined member. That covers the first undefined value after the last member, the interior hole `(BodyTargetKind)0` and any stray row. Keyed tables take the same walk through `ContainsKey`, plus the exact key-set comparison.
- **L1 independent oracle.** `Selected` and the trigger record writer compute the named slot from `kind == BodyTargetKind.NamedBody`, not from `BodyTargets.Named`.
- **L3 `RatioUnit`.** The comment and D9 now say that `driving == driven` is checked first, so two ends of one undefined kind read as dimensionless. Only an undefined driving kind beside a different driven kind has no unit. Every such entry is refused on `.Coordinates`.
- **L4, F6 columns.** `EachCoordinateKindAdmitsItsActuatorBindings` (9 cases) binds each actuator flavour to a driven and an undriven joint of each kind through bundle validation of the Motor, covering `ExcludedActuator`, `DriveOptionalActuator` and `HasDrive` per kind with positive and refused cases. `ATransmissionEndIsBoundedByItsOwnKindsJointCount` (2 cases) uses the Wound spring with one slider and two hinges, so a swap of the `Count` rows fails. G2's shaft mode now asserts that the Motor's battery falls in the unpaid control too; only the shaft link pays the jet. The electrical mode asserts that its linked battery falls when paid and stays full when unpaid.
- **F7 `CoordinateSlotRow`.** Inlined. `WriteWorkWindowAdmission`, `CoordinateSlot` and `ReadCoordinate` each do their own `CoordinateSlots.TryGetValue` with the miss branch and message at the site, as the boundary "no lookup helper unifies the refusals" requires (D8; this supersedes E2's naming of `PhysicsGpuAbi.CoordinateSlotRow`).
- **Checks.** Core build and the test-project build: 0 warnings, 0 errors. Incremental solution build: 0 warnings, 0 errors (`.tools/s6g-evidence/partA-build-solution.log`). `MechanicalKindRouteTests`: 89 passed, 0 failed, 0 skipped (`partA-route.log`; 76 plus 13 new). Affected classes (E3's list plus `Chamber*`, `ContactWork*`, `Trigger*`, `Airflow*`, `Fan*`, `PhysicsGpuAbi*`, `Presentation*`, `Bellows*`, `Capture*`): 1,454 passed, 0 failed, 0 skipped (`partA-affected.log`). No full round was run (coordinator direction); it runs once on the merged tree.
- Committed through the hook as `8d83e45d` (sole parent `342f10ca`; hook Anvil scan 0 findings, scoped tests 151 passed, 0 failed, 0 skipped).

## E9 Merge at the publication token (Part B, 20 December 2026)

- Token from the coordinator: `origin/main` `7501b7c35a498f595aea1fa150d6bdeee42f933d` (S6e and S6f published). `git merge --no-commit --no-ff origin/main` on `8d83e45d`. Textual conflicts: `RunControlBindings.cs`, `AirflowSceneValidation.cs`, `TODO.md` and `sprint-status.yaml`; every other shared file merged cleanly, and `DenseRoutes.cs` was identical on both sides.
- **F4.** `RunControlBindings.Lanes` keeps S6e's `LaneBinders` loop; the `RevoluteDriveTarget` binder row counts hinges whose drive passes `MechanicalValueSources.ReadsPlainParameter(drive.TargetSpeed, key)`. `AirflowSceneValidation` keeps this slice's `InputAdmission` table; its Electrical row reads S6e's `SupplyNodeRoutes.CarriesLoads(consumer.Kind)`. Records keep both sides (S6e's lane line and this slice's; the S6e and S6f sprint keys as main has them, s6g in progress). `grep` over the merged sources: 0 hits for `Source: MechanicalValueSource.Parameter`, 0 for `!= SupplyNodeKind.Consumer`.
- **F3.** `SupplyConsumerRoutes` builds its rows once (`Rows`), its dense table from them, and `Drives`, the coordinate column's inverse, built with `Add`. `TryGetDrive(CoordinateKind, out SupplyConsumerKind)` reads it. `CompiledCoordinateRoute.Consumer` is deleted; `WorkshopPhysicsCompiler.TryDriveConsumer` (inverse, consumer row `Of`, coordinate row `Identity`, compiled `Reference`) serves `WorkshopSupplyCompiler.Consumer` and `WorkshopSceneCompiler.ResolveActuator`, each keeping its own refusal. The guard gains `Resolves<CoordinateKind>(kind => TryGetDrive(kind, out var consumer) && CoordinateOf(consumer) == kind)`.
- **F2.** `WorkshopDeclaredPresentation.ActuatorOwner` replaces the per-kind ternary with the consumer row's coordinate, the `CoordinateKinds` row and the ABI `CoordinateSlots` row's `Bodies`; its unreachable miss is an accepted deviation (contract D12). `WorkshopSimulation.cs:626`, `MechanicalLinkPresentation.cs:49` and the drive-target lane literal are kept (D12).
- **Correction after the merge commit `998c2bfa`.** That commit tabled `WorkshopSimulation.cs:626` with a new `CoordinateKindRoute.ZeroAtAdmission` column. Before the round I checked for a test that tells that column's rows apart, and found none. No test reaches "Admission retained revolute travel", and none shows an admitted slider away from zero. The column was therefore an unproven claim. It is removed, and the check is back to S6e's single comparison. The full round started on `998c2bfa` was stopped (my own background task) before it finished. No result from it is used.
- **F5.** The supply-target descriptor-type switches cite S6e's Never list (`spec-s6e-supply-control-port-route-tables.md:44`) and D7 (contract D5).
- **G6 on the merged tree** (same three queries and grouping, `.tools/s6g-evidence/g6/merged-*`; 820 grouped lines). Enums checked: the five S6g enums; S6e's fourteen (`SupplyNodeKind`, `SupplyConsumerKind`, `SupplyTerminal`, `LogicGateOperation`, `RunControlLane`, `RunControlValueKind`, `SimulationDomain`, `WorkshopConnectionDomain`, `PortDirection`, `PortSignalKind`, `PortRole`, `WorkshopPortDirection`, `WorkshopSignalKind`, `ParameterUnit`); and S6f's (`ColliderShapeKind` in both layers, `ShapeKind`, the private placement shape).
  - S6g enums: 0 grouped sites. S6f enums: 0 grouped sites.
  - S6e enums, production members, each classified by S6e's run log E5:
    - `SupplyRoute.cs:197` and `:357` (`SupplyTerminal`): behaviour rows and `Resolve` input reads.
    - `BundleValidator.cs:264` (`SimulationDomain`): kept `:268` and `:272`.
    - `BundleValidator.cs:855` and `:924`, `EnergyStoreValidation.cs:59`, `MechanicalProduct.cs:25` (`ParameterUnit`): unit declarations as argument uses, and the kept `HasPowerUnits`.
    - `SupplyBundleValidation.cs:149` (`PortDirection`): kept `:161`.
    - `SignalContracts.cs:37` (`PortDirection`): an out-of-scope table.
    - `MechanicalTransmissionValidation.cs:9` (`PortRole`): `PortCoordinates` argument uses.
    - engine `WorkshopConnections.cs:133` (`WorkshopPortDirection`): S6d signal semantics.
  - S6e enums, other hits: eleven element declarations (`SupplyTerminal` and `ParameterUnit` in package data), which are not dispatch. Five test files under `tools/*.Tests` slip past the scan's test glob; they are test code, outside the inventory.
  - Type scan: `SupplyBundleValidation.cs:100`, `WorkshopSupplyCompiler.cs:75` and `:94` are S6e's record-type exclusions (F5). The rest are diagnostic record types in the observation codec and projection and Roslyn syntax types in tools, outside S6's capability scope.
- **Single-member references of the S6g enums on the merged tree** (`grep '\bEnum\.[A-Z]'` over production sources):
  - `CoordinateKind`:
    - Table rows: `CoordinateKinds`, `PackageCoordinates`, `CompiledCoordinates`, `CoordinateSlots`, `JointOwners`, `CoordinateBindings`, and S6e's `SupplyConsumerRoutes`.
    - Value construction: `ConstraintCoordinateReference`'s constructors, `DeclaredPhysics.cs:104` and the element packages.
    - The contract's kept list, now at merged line numbers, with S6e's `MechanicalLinkPresentation.cs:49` and `WorkshopSimulation.cs:626` added.
    - No other site.
  - `ContinuousWorkInputKind`: the five table layers and the descriptors' declared kinds.
  - `BodyTargetKind` and `TargetSelectorKind`: table rows, `TargetSelector`'s factories and one validation fixture value (`ChamberActuatorValidation.cs:48`).
  - `MechanicalValueSource`: table rows and the `MechanicalValue` and `MechanicalOperand` factories.
- **Single-member references of S6e's and S6f's enums** in the 42 C# files that carry S6g hunks against `7501b7c3` (`git diff --name-only 7501b7c3 HEAD -- '*.cs'`, then the same grep for the fourteen S6e enums, both `ColliderShapeKind`s and `ShapeKind`). Each hit maps to S6e run log E5 or S6f's kept list (`spec-s6f-shape-pair-tables.md:74-77`, run log E12) at its merged line:
  - Table rows and keys: `SupplyRoutes.cs` (S6e's table file, plus this slice's inverse), `SupplyBundleValidation.cs:68-74`, `SupplyRoute.cs:190-193`, `:211-215`, `WorkshopCompiledScene.cs:127-140`, `RunControlBindings.cs:27`, `:30`, `PackageCoordinates.cs:24`, `:27`.
  - Unit declarations as argument uses (S6e E5): `AirflowDomain.cs:55-59`, `:180-181`; `BundleValidator.cs:733-932`; `ChamberActuatorValidation.cs:35`; `DrivenSurfaceValidation.cs:48`; `MechanicalTransmissionValidation.cs:61`; `MechanicalValueDomain.cs:121`; `SignalBundleValidation.cs:158`, `:171`, `:202`; `SupplyBundleValidation.cs:130-132`.
  - Unit rules (S6e E5, shifted by S6g's edits):
    - `MechanicalProduct.cs:26-27` (was `:29-30`).
    - `AirflowDomain.cs:124` (was `:123`).
    - `MechanicalTransmissionValidation.cs:55` (was `:84`).
    - `MechanicalValueDomain.cs:47` (was `:18`).
    - `SignalBundleValidation.cs:238`.
    - `SupplyBundleValidation.cs:134` (was `:135`).
  - Own-domain selection (S6e E5):
    - `AirflowDomain.cs:173-174` (was `:156`, with its port direction in the same predicate).
    - `BundleValidator.cs:270`, `:274` (was `:268`, `:272`).
    - `MechanicalTransmissionValidation.cs:43`, with `:19-20` the `PortCoordinates` argument uses.
    - `SignalBundleValidation.cs:21`, `:54`, `:58`, `:195-196`.
    - `SupplyBundleValidation.cs:19`, `:159`, `:163` (was `:160`, `:164`).
    - `WorkshopSupplyCompiler.cs:30`.
    - `WorkshopPhysicsCompiler.cs:607` (was `:582`).
    - `WorkshopPhysicsCompiler.Airflow.cs:100` (was `:79`).
  - Energy path and direction (S6e E5): `SupplyBundleValidation.cs:160` (was `:161`); `SupplyRoute.cs:81`, `:445`. `SupplyRoute.cs:198`, `:201` and `:379-384` are behaviour rows and `Resolve` input reads.
  - S6d signal semantics (S6e E5): `SignalBundleValidation.cs:71`.
  - S6f's kept shape checks:
    - `BundleValidator.cs:465` (main `:468`, the cylinder's radial lanes).
    - `BundleValidator.cs:536` (main `:539`, S6f E11's `:530`).
    - `DrivenSurfaceValidation.cs:30`, `SignalBundleValidation.cs:221`, `PhysicsGpuAbi.cs:445` and `PhysicsDeclarations.cs:368`.
  - Value construction: `WorkshopPhysicsCompiler.cs:212` (a plane collider) and `WorkshopSupplyCompiler.cs:110` (a consumer node).
  - No hit maps to neither list. Sites in files that S6g did not touch are unchanged from main, so their published classifications apply as written.
- Every in-scope enum of S6c to S6g has a route test:
  - S6g's: E6.
  - S6e's: `EveryClosedValueHasExactlyOneRoute`.
  - S6f's: its shape route tests (`ShapeRouteTests`).
  - S6c's and S6d's: their published guards.
- **Checks before the merge commit.** Incremental solution build: 0 warnings, 0 errors. Test-project build: 0 warnings. `MechanicalKindRouteTests` and the affected classes (`*RouteTests`, `Supply*`, `RunControl*`, `Airflow*`, `Fan*`, `Presentation*`, `Motor*`, `LinearPusher*`, `PoweredGate*`, `Actuator*`, `Admission*`, `Transmission*`, `Clutch*`, `Windmill*`, `Conveyor*`): 2,048 passed, 0 failed, 0 skipped (`.tools/s6g-evidence/partB-affected.log`).
- **Prediction for the merged full round:** main's 9,224 (`CuriousContraptions.tests` 8,364) plus this slice's 89 cases: 9,313 (`CuriousContraptions.tests` 8,453), 0 failed, 0 skipped.
- Commits: the merge `998c2bfa` (parents `8d83e45d`, `7501b7c3`; hook Anvil 0 errors, scoped tests 151, 0 failed, 0 skipped) and the correction `5c211d64` (sole parent `998c2bfa`; hook Anvil 0 errors, 151, 0 failed, 0 skipped). Before the correction, its scoped run was clean: `MechanicalKindRouteTests`, `Admission*`, `Presentation*` and `*RouteTests` passed 1,263, 0 failed, 0 skipped, on a solution build with 0 warnings.

## E10 Full local round on the merged tree

- One pass of `.tools/s6g-evidence/round-merged/verify.sh` (raw logs beside it), `CSHARP_STATIC_GATE_BINLOGS` set to its `binlogs` directory. `env.log` (Sun 20 December 07:17:38 AWST) records HEAD `5c211d64` before and after the round, an empty `git status` both times, SDK 10.0.403 with `wasm-tools` 10.0.114/10.0.100, and Node v26.12.1.
- `git diff --check 7501b7c3 HEAD`: clean.
- The five compiler-log builds, nonincremental: playtest, solution and web each 0 warnings, 0 errors; `CheckStagedTests.cs` and `VerifyPolicy.cs` built. Five binlogs.
- AC2, maintainability gate: violations 0 (metrics 0, coupling 0), PASS.
- Registration check: `CuriousContraptions.tests` 651, `E2eRunner.Tests` 97, `BundleElements.Tests` 208, `Coverage.Tests` 87, `WorkerAotGuard.Tests` 17; 0 failed, 0 skipped.
- AC3, full local round (deferral filter only):

  | Project | Passed |
  |---|---|
  | `CuriousContraptions.tests` | 8,453 |
  | `E2eRunner.Tests` | 374 |
  | `BundleElements.Tests` | 334 |
  | `Coverage.Tests` | 135 |
  | `WorkerAotGuard.Tests` | 17 |
  | **Total** | **9,313** |

  Every project had 0 failed and 0 skipped. This is the prediction exactly: main's 9,224 plus the 89 cases.
- This entry and the acceptance table row are committed on top of `5c211d64` as records only. The round's tree is `5c211d64`.

## E11 Recheck repairs and the final round (20 December 2026)

- Blind recheck Low: `EachCoordinateKindAdmitsItsActuatorBindings` gave hinges and sliders the same driven-then-undriven layout, so a `HasDrive` row swap between the two kinds would pass. The sliders are now undriven then driven, and the prismatic cases' indices follow (the driven slider is index 1; the excluded revolute-angle case binds the driven slider, so only the exclusion refuses it).
- Prediction before the run: all 89 route cases pass. Reasoned from `PackageCoordinates` and `BundleValidator.PresentationBindingActuator`, without a mutant: with the rows swapped, the revolute joint drive at index 0 (expected admitted) would read `Sliders[0]`, which is undriven, and be refused. The revolute joint drive at index 1 (expected refused) would read the driven `Sliders[1]` and be admitted. The prismatic joint drive at index 1 (expected admitted) would read the undriven `Hinges[1]`, and at index 0 (expected refused) the driven `Hinges[0]`. Four cases fail under the swap.
- Result: test build 0 warnings; `MechanicalKindRouteTests` 89/0/0, as predicted.
- Informed recheck R1: Boundaries (Always) and Design Note 1 name D9, D12 and the M1 admission change; Design Note 6 points to the kept single-member reference list. Both findings are in the Review Triage Log.
- Commit `bc6fc1a0` through the hook: 151/0/0.
- Final round: one pass of `.tools/s6g-evidence/round-final/verify.sh` (raw logs beside it), `CSHARP_STATIC_GATE_BINLOGS` set to its `binlogs` directory. `env.log` (Sun 20 December 07:48:53 AWST) records:
  - HEAD `bc6fc1a0` before and after, with an empty `git status` both times;
  - origin/main `7501b7c3`;
  - SDK 10.0.403 with `wasm-tools` 10.0.114/10.0.100, and Node v26.12.1.
- `git diff --check origin/main HEAD`: clean.
- The five compiler-log builds (nonincremental, five binlogs): playtest, solution and web each had 0 warnings and 0 errors; `CheckStagedTests.cs` and `VerifyPolicy.cs` built.
- AC2, maintainability gate: violations 0 (metrics 0, coupling 0), PASS.
- Registration check: `CuriousContraptions.tests` 651, `E2eRunner.Tests` 97, `BundleElements.Tests` 208, `Coverage.Tests` 87, `WorkerAotGuard.Tests` 17; 0 failed, 0 skipped.
- AC3, full local round (deferral filter only): `CuriousContraptions.tests` 8,453, `E2eRunner.Tests` 374, `BundleElements.Tests` 334, `Coverage.Tests` 135, `WorkerAotGuard.Tests` 17. **Total 9,313**, with 0 failed and 0 skipped in every project. This matches the prediction: 9,313 plus no new cases, since the fixture change moves cases without adding any.
- This entry and the acceptance table row are records only, committed on top of `bc6fc1a0`. The round's tree is `bc6fc1a0`.

# S6g mechanical kind tables run log

## E1 Entry and baselines (20 December 2026)

- Implementation owner: agent `af5ec64e42c5d67d4`, launched without isolation in the worktree `lane-basketball-seam-flush`, branch `s6g`, created from `origin/main` `cf3b862ba319da45eaa0f750c240854e3a2b0cfe`. Pinned toolchain `~/.local/share/tim-toolchain` (SDK 10.0.403, `wasm-tools` 10.0.114/10.0.100, Node v26.12.1; `.tools/s6g-evidence/env-check.log`).
- Baseline full round (EL-223's publication, round 5 on the same tree content): 9,056 tests, `CuriousContraptions.tests` 8,196, 0 failed, 0 skipped.
- AC1 baseline: CA1502 at 12 over the whole solution, nonincremental, separate artifacts path (`.tools/s6g-evidence/cc12/baseline-*`): 330 entries.
- AC5 baseline: the scratch harness `.tools/s6g-evidence/ac5/MechanicalKindPerf.cs` (never committed; compiled into the test project only through `bench.targets`) on an unmodified `git archive` of `cf3b862b`. Five runs, each printing a run median: engine ns/tick 513,216.0, 555,472.8, 484,790.2, 465,742.7, 529,641.8; `MatchesTarget` ns/call 27.72, 26.40, 24.75, 24.69, 26.77; load averages 24.13/24.95/17.36. The AC5 bounds are the slowest run medians: 555,472.8 ns/tick and 27.72 ns/call. Every run read the same jet work `[26.56, 26.56, 22.68]` over 3,240 ticks.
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
- Candidate run medians: engine ns/tick 380,622.5, 578,808.5, 458,792.5, 458,531.5, 384,577.8 (median 458,531.5); match ns/call 24.06, 24.10, 24.93, 24.26, 32.62 (median 24.26). Interleaved baseline run medians: engine 482,271.7, 397,440.0, 393,941.7, 396,556.2, 556,685.5 (median 397,440.0); match 32.02, 32.68, 32.60, 32.57, 24.29 (median 32.57).
- AC5: the candidate's median of run medians is not above the slowest baseline run median on either measure (458,531.5 ≤ 555,472.8 ns/tick; 24.26 ≤ 27.72 ns/call). Met on its stated bound. Against the interleaved baseline the candidate's medians are higher per tick (458,531.5 against 397,440.0 ns/tick) and lower per match (24.26 against 32.57 ns/call); the per-tick run medians of both trees span about 380,000 to 580,000 ns/tick, so the interleaved difference is within the run-to-run spread. No further runs were made (no performance gate, lesson 6). The jet work read `[26.56, 26.56, 22.68]` in every candidate and baseline run.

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

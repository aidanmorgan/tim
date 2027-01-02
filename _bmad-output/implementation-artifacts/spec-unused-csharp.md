---
title: 'Delete the C# members that nothing uses'
type: 'chore'
created: '2027-01-01'
status: 'done'
baseline_commit: '2808879a'
review_tier: 'engine'
---

# Contract

Every member on the list agreed with the coordinator on 1 January 2027 goes, together with what only served it. No behaviour, wire record, save or struct layout that crosses a boundary changes. Nothing else is tidied. No stub, alias or obsolete marker stays.

Each member was looked up in all C#, TypeScript, scenes, resources, shaders, schemas and JSON, and as a signal, an `[Export]`, a name used by reflection, serialized data and an asserted size. No use was found. No test existed only for one of them, so no test is deleted.

# Removed

| Where | Members | What went with them |
|---|---|---|
| Abstractions | `TargetMask.Intersects(TargetMask)` | The overload on spans stays: the routes use it |
| Abstractions | `SupplyOutputRead.IsSupplied` | `SupplyOutput.Supplied`, which then had no reader, and its computation in `SupplyRoute`. The tests that build a `SupplyOutput` lose that argument, which always equalled `Powered` |
| Abstractions | `PreparedEventRing.ReplacesRing` | Its constructor parameter |
| Abstractions | `UiCurveDeclaration.IsDeclared` | |
| engine/gpu | `ElementPortCatalogue.Declares`, `PhysicsGpuAbi.ReadGasMaterial`, `PuzzleCatalogue.Contains`, `WorkshopConnections.HasSource`, `WorkshopInstances.Find<T>` | |
| engine | `MachineWorld.InitializeWorkshop()` without arguments, `MachineWorld.Bodies`, `MachinePart.Uid` | The list `_bodies` and its two writes |
| ui | `WorkshopArtwork.Line` | |
| Simulation | `AirflowBranch.Row` and `Rate()`, `RowShaftAllowances`, `RowPayers`, `RowAirflowLimits`, `RowAirflowPayers` | The fields behind them stay: the solver reads them |
| Constants | `EventRecordProducer.HorizonSeconds`, `MechanicalLinkPresentation.PositionAllowance`, `PhysicsGpuAbi.PrimarySegmentSteps` | The comment on `ChordAllowance` now carries the reason of `PositionAllowance` |
| Written, never read | `SimJoint.Retention` | Its two writes. `SimMechanicalTransmission.Retention` is another field, and is read |
| Second part | `BrowserWorkshopClient.Create(core, bundle, diagnostics)` | Nothing. The page starts its own observation and calls the other `Create`, which keeps the refusal outside a browser |
| Second part | The constructor of `ImpulseJacobian` that takes spans | Its five fields, and the half of `Get` that read them |
| Second part | `PhysicsGpuAbi.MechanicalTransmissionWindowDrivenAAngularOffset` and `MechanicalTransmissionWindowDrivenBAngularOffset` | Nothing. The record keeps its layout: the code reaches these two places as the velocity offset plus 12, and the comment above the record still gives 148 and 172. The tree has no shader, and no TypeScript reads them |
| Second part | `DriverVocabulary.PlacingMethods` in `tools/E2eRunner` | Its comment; the part that still holds moved to `ToolEnum`. `TimingDeclarationTests` names the two calls in its own pattern |

# Follow-up, after this slice

**Done in [spec-csharp-quality-rules.md](spec-csharp-quality-rules.md):** the six members are deleted and the check is `CSharpStaticGateTests.EveryMemberHasAUse`. What follows is how it was planned.

Condition: lane random-machines is on main. It changes `Simulation/Rows/` and `WorkshopCollisionKernels.cs`, and it keeps all six members, so its merge does not remove them. The coordinator decided this on 1 January 2027.

| Member | File |
|---|---|
| `WorkshopCollisionKernels.ApplyImpulse` | `CuriousContraptions.Simulation/WorkshopCollisionKernels.cs` |
| `WorkshopCollisionKernels.PointVelocity` | `CuriousContraptions.Simulation/WorkshopCollisionKernels.cs` |
| `IslandKernel.Mobility` | `CuriousContraptions.Simulation/Rows/IslandKernel.cs` |
| `KernelResult.RowCount` | `CuriousContraptions.Simulation/Rows/IslandKernel.cs` |
| `KernelResult.BodyCount` | `CuriousContraptions.Simulation/Rows/IslandKernel.cs` |
| `ConstraintRowData.Error` | Declared, and named in the summary, in `CuriousContraptions.Simulation/SimConstraintSources.cs`; its only write is in `CuriousContraptions.Simulation/Rows/ServoCommands.cs` |

The same follow-up adds the check that refuses new unused members. The check allows no exception, so it would fail on those six in every lane's commit. Its place is a guard in `CSharpStaticGateTests`, because a check that needs types or build data stays a C# guard.

The check must cover private members too. IDE0051 is on as a warning, but it reports nothing in a type that holds `stackalloc`, a `fixed` block, a pointer access or `dynamic`, so it never saw the private `IslandKernel.Mobility`. A project outside the tree showed this on SDK 10.0.403: ten classes, each with the same unused private method. The four with one of those constructs got no warning. The other six did, among them one whose `stackalloc` stands only in a nested type.

# Publication

The slice is on main as part of `2390e466`, together with `csharp-rules-2`. The full round on that commit had no failure: 13,660 passed, 0 failed, 0 skipped. Its review passed, and so did the live playtest of 2 January 2027. The details are in [the other record](spec-csharp-async-rules.md#approval-and-publication).

# CA1812

The rule refuses an internal class that nothing creates. It is on in `.editorconfig` and in the copy of it in `CSharpStaticGateTests.cs`. `ignore_internalsvisibleto = true` widens it: without that option it passes over every assembly that shows its internals to a test project.

It found one class in the solution, and none in the closed files: `TestListing.Listed` in `tools/TestRound`. That class was used, but only the JSON reader created it, by reflection. The compiler now writes that reader (`ListedTests`), as in `tools/anvil/VerifyPolicy.cs`, with the same two strict options, so the code that creates the class can be seen.

# The ownership tool

The blind review found that `OwnershipPolicy.Expected` in `tools/Ownership` still named `MachineWorld._bodies`, so `Ownership --oracles .` would have ended in an unhandled exception. The entry is gone, and the README says four members. `OwnershipPolicy.RequireDeclared` now refuses a policy that names a missing member, and says which. `OwnershipPolicyTests` in `tools/Coverage.Tests` looks every name up in the source, so the next deletion or rename fails a test. A search for the other removed members, by name and by documentation id, found them only in historical documents.

`Ownership --oracles .` itself does not pass: it stops before it reads the policy, on compile errors in the compilations it puts together. That is recorded in [deferred work](deferred-work.md#ownership-oracles-do-not-run).

# Run log

SDK 10.0.403, Node 26.12.1.

- First solution build: 4 errors, all in tests that still gave `SupplyOutput` its third argument. Corrected.
- Then 0 warnings and 0 errors each, compiled anew: the solution, the solution with `PlaytestDiagnostics=true`, `CuriousContraptions.Simulation`, and the web host in Debug. The last two were built before that correction, which touched only the test project; neither compiles it.
- 23 affected test classes with `tools/TestRound` on the clean commit d5de984b: 1,095 passed, 0 failed, 0 skipped. An earlier run on it failed 15 source-scan tests, only because it was started without the compiler logs they read. The amended commit adds these lines and nothing else.
- Second part, on ccc3a781 (merge 3c3f3a90): CA1812 reported one warning in the solution. After the repair, 0 warnings and 0 errors, compiled anew: the solution, the solution with `PlaytestDiagnostics=true`, the web host in Debug, and the two programs in `tools/anvil`.
- Then the type check of the browser suites (4e553d76) was merged as 7d078b8b, without a conflict and without a file in common with this slice. The removals of the second part are 5e684318.
- PLAY-NEXT part A (fb5a8f9c) was merged without a conflict. To need one commit check instead of two, that merge commit also carries CA1812, the repair of the ownership tool and this record. It is efb064f8.
- On efb064f8, 0 warnings and 0 errors, compiled anew: the solution, the solution with `PlaytestDiagnostics=true`, the web host in Debug, and the two programs in `tools/anvil`.
- 39 affected test classes on efb064f8 (run `20270101T145318.8874850Z-fa14278d`): 2,003 passed, 0 failed, 0 skipped. That is 1,842 in 33 classes of `CuriousContraptions.tests`, 143 in 4 of `tools/E2eRunner.Tests` and 18 in 2 of `tools/Coverage.Tests`.
- The full round on efb064f8 **failed** (run `20270101T154649.5343020Z-4dd32c75`): 13,596 passed, 2 failed, 0 skipped. Both failures are in `FallenPartTests`: `AFallAfterTheGoalsPartHasItsReadingTime` and `TheNameOfTheMarkedPartGoesWithTheView`. They met the limit of 30 seconds of real time at `FallenPartTests.cs:344`, at a machine load of about 80.
- That class alone, 35 tests, in three runs. The coordinator ran the first two and measured the loads:
  - on efb064f8 at a load of about 100: 4 failed (run `20270101T155211.1900030Z-f6076750`);
  - on efb064f8 from a load of 31: all passed in 51 seconds (run `20270101T160642.6879810Z-f5206d83`);
  - on fb5a8f9c, main without this slice: passed (run `20270101T133901.4123940Z-c211ad78`), and no faster.
- So the load of the machine is the cause, not this slice. Another lane repaired the limit.
- That repair, the typed lint of the browser suites (03761b64) and the quicker commit check came in with the merge of 49272c4d into `csharp-rules-2`, which holds this slice. The one conflict was in `deferred-work.md`, where both sides had added entries; all of them stay.
- Not built here: the Release workers and the web publish, which are CI's.

---
title: 'Delete the C# members that nothing uses'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '2808879a'
review_tier: 'set by the coordinator'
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

# Still waits

- Until `Simulation/Rows/` and `WorkshopCollisionKernels.cs` are free: `ApplyImpulse`, `PointVelocity`, `IslandKernel.Mobility`, `KernelResult.RowCount` and `KernelResult.BodyCount`.
- `ConstraintRowData.Error` waits with them: its only write is in `Rows/ServoCommands.cs`. The summary of the struct names it too.
- The one full round, on the final commit.

Without a caller since this change, and not on the agreed list, so they stay until the coordinator decides: `BrowserWorkshopClient.Create(core, bundle, diagnostics)`, and the constructor of `ImpulseJacobian` that takes spans.

# Run log

SDK 10.0.403, Node 26.12.1.

- First solution build: 4 errors, all in tests that still gave `SupplyOutput` its third argument. Corrected.
- Then 0 warnings and 0 errors each, compiled anew: the solution, the solution with `PlaytestDiagnostics=true`, `CuriousContraptions.Simulation`, and the web host in Debug. The last two were built before that correction, which touched only the test project; neither compiles it.
- 23 affected test classes with `tools/TestRound` on the clean commit d5de984b: 1,095 passed, 0 failed, 0 skipped. An earlier run on it failed 15 source-scan tests, only because it was started without the compiler logs they read. The amended commit adds these lines and nothing else.
- Not built here: the Release workers and the web publish, which are CI's.

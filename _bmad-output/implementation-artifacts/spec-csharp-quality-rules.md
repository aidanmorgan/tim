---
title: 'The last C# quality rules'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: 'bc0cc541'
review_tier: 'engine'
---

# Contract

The C# rules that were still off go on, and the code that they refuse is repaired. The game behaves as before. No exemption, no suppression and no weakened test. Each part is a commit of its own, and each rule is shown to refuse a planted defect and to accept the repaired code.

| Commit | What it holds |
|---|---|
| 1 | VSTHRD002 (a wait that blocks a thread) goes on. A guard refuses members without a use, and the six known ones are deleted |
| 2 | VSTHRD110 (a task that nobody keeps) goes on with its repairs in `ui/`, and a lint rule refuses `_ = SomethingAsync()` |
| 3 | Writable static state goes, with a rule that refuses it |
| 4 | Typed identities in place of the raw `ulong` ones of the memory layout |
| 5 | IDE0004 (casts that do nothing), if it runs in the build without false alarms |

# Blocking waits

- `NativeClient`, the browser that the tests stand in for, blocked in its constructor and its `Dispose`. It is now made with `await NativeClient.CreateAsync(…)` and is an `IAsyncDisposable` that keeps the task of the retirement and awaits it. About 185 uses in 28 files follow.
- Work that must be over when the call that started it returns goes through `Finished.Work` or `Finished.Value`. They never wait: work that is still under way fails the test there. The analyzer accepts a result that is read after `IsCompleted`, and refuses `.Result` and a wait without it.
- `EventRingProducerTests` runs its worker with `FinishedProcess.RunAsync`.
- `EditorCompletion` in `PalettePlacementTests` keeps the continuation that it starts, and its owner awaits it.

# Members without a use

`CSharpStaticGateTests.EveryMemberHasAUse` reads every recorded compile, so a use in any project, configuration or test counts. IDE0051 sees private members of one project only, and none of a type with unsafe code.

- No use: an assignment to a field or an automatic property, a member's use of itself, and a name in a comment.
- Not asked for a use: overrides, implementations of an interface, entry points, members that the page, native code, the runtime or xUnit calls by an attribute, names that the compiler calls by pattern, the state of a record and of a type with a declared layout.
- It does not see two dead members that use each other, a type that only its own members use, or a member that only a test uses.
- A use of an implementation is a use of the interface's member.
- Only files of the repository are asked, not what a generator writes.
- An interface's member is asked like any other: a service that nobody asks for through its interface goes, and its forwarding implementation with it.

Deleted, because nothing read them:

| Where | Members |
|---|---|
| The six known before | `WorkshopCollisionKernels.ApplyImpulse` and `PointVelocity`, `IslandKernel.Mobility`, `KernelResult.RowCount` and `BodyCount`, `ConstraintRowData.Error` |
| `PhysicsGpuAbi` | `PoseBytes` and the padding offsets `ContactRowCollider…`, `GasDeclaration…`, `GasShape…`, `InventoryMass…`, `Ambient…`. The records keep their layout |
| Game | `KernelResult.AdmittedRows`, `MachineWorld.Substeps`, `WorkshopDeclaredPresentation.Track.Integrity`, `AnimationImpulseState.Occurrence.Id` |
| Interfaces of `CuriousContraptions.Abstractions`, with their implementations | The next table |
| Tools | `IBundleWatcher.FirstChange`: a change reaches the run through the event `Changed` |
| Tests | `NativeTestBoundary` (five texts), `NativeTestEnvironment.Source` and `CertificateBundle`, in `RowKernelPerformanceFixtures` `RestingGridSides`, `FairValidFromTick`, `FairMovingBodies`, `FairMovingSpeed`, and of its `FixtureRun` `Body` and `MovingFasterThan`, `HeldTransport.LastInputs`, `FakeLauncher.Start` |

The reason is the same for every interface member here: it has no caller in any recorded compile, neither through the interface nor through the class that implements it. The static class that an implementation forwarded to stays.

| Interface | Implementation | Members deleted from both | Forwarded to |
|---|---|---|---|
| `ICompiledMemoryLayout` | `CompiledMemoryLayout` | `BodyOffsets`, `ColliderOffsets`, `MaterialOffsets`, `SensorOffsets`, `GuideSlots`, `GuideOffsets`, `TriggerSlots`, `TriggerOffsets`, `ContactWorkSlots`, `ContactWorkOffsets`, `EnergyStoreSlots`, `EnergyStoreOffsets`, `OrientationSensorSlots`, `OrientationSensorOffsets`, `ElectricalSourceOffsets`, `PrismaticSlots`, `PrismaticOffsets`, `RevoluteSlots`, `RevoluteOffsets`, `CompliantSurfaceSlots`, `CompliantSurfaceOffsets`, `MechanicalTransmissionOffsets` | Its own tables, which the `Get…` readers still use |
| `ICompiledMemoryLayout` | `CompiledMemoryLayout` | `GetIntegrityObserverSlot`, `GetSensorSlot`, `GetGuideSlot`, `GetContactWorkSlot`, `GetFiniteWorkActuatorSlot`, `GetOrientationSensorSlot`, `GetCompliantSurfaceSlot` | Its own tables. Six of them had no other reader and go too, with the lines that filled them: `_integrityObserverSlots`, `_guideSlots`, `_contactWorkSlots`, `_finiteWorkActuatorSlots`, `_orientationSensorSlots`, `_compliantSurfaceSlots` |
| `IScheduleCodec` | `CoreScheduleCodec` | `WriteCadence`, `CadenceBytes` | `WorkshopCadenceWire` |
| `IScheduleCodec` | `CoreScheduleCodec` | `PrepareBytes`, `PayloadBytes`, `WriteHeader` with a payload length (the one without stays), `WriteSchedule`, `ReadSchedule`, `WriteCommit`, `ScheduleBytes` | `WorkshopScheduleWire` |
| `IAnimationCodec` | `CoreAnimationCodec` | `Validate`, `IsChannel`, `ControlSequenceOffset`, `ControlGenerationOffset`, `ControlKindOffset`, `ControlVisibleOffset`, `ControlTargetOffset`, `ControlWorldOffset`, `ControlFromOffset`, `ControlToOffset`, `ControlCurveOffset`, `ControlEventOrdinalOffset`, `ControlEventPhaseOffset`, `ControlDurationOffset`, `ControlPropertyOffset` | `WorkshopAnimationWire` |
| `ICommandCodec` | `CoreCommandCodec` | `DecodeCommand`, `EncodeObservations` | `WorkshopWireFlatBuffers` |
| `ICanonicalBodyCodec`, whole | `CoreCanonicalBodyCodec`, whole | `Encode`, `Write`, `Decode` | `CanonicalBodyCodec` |
| `IRuntimeCodecs` | `CoreRuntimeCodecs` | `Bodies` | `CoreCanonicalBodyCodec` |
| `IMemoryServices` | `CoreMemoryServices` | `Admit`, `Complete` | `WorkshopMemoryQuery` |
| `IRunControlServices` | `CoreRunControlServices` | `Resolves`, `BoundsAdmitted` | `RunControlLanes` |
| `IPresentationServices` | `CorePresentationServices` | `EventTime` | `WorkshopDeclaredPresentation` |
| `ICoreServices` | `CoreServices` | `ConsumeCapture` | `CaptureLatchController` |
| `ICoreServices` | `CoreServices` | `CreateSimulation` | The constructor of `WorkshopSimulation` |
| `IAnimationBatch` | `AnimationBatch` | `ScheduledCount`, `ScheduledBindingAt` | Its own list of active bindings |

`WireEnumMirrorTests.TheCanonicalBodyCodecHasNoProductionCaller` allowed the codec's interface and adapter to name it. Both are gone, so it allows the codec's own file only. Two planted cases of its rule reached the codec through `IRuntimeCodecs.Bodies`. That way no longer exists, so they are deleted; the cases for the static call, the extension call and the codec's own sets stay.

Two that had no reader have one now. `Program.Running` of the web page holds the engine from the start, and a failed start disposes it from there, so after one it holds the disposed engine and not null; the program ends then, as before. `Workshop.FineScroll` is awaited by the tests that open the exact controls.

# Run log

- 2 January 2027, measured before the repairs: VSTHRD002 12 findings, all in tests; VSTHRD110 30, of which 28 in `ui/` and 2 in `PalettePlacementTests`.
- 2 January 2027, after the repairs of the first commit: the five strict builds have 0 warnings and 0 errors, `EveryMemberHasAUse` names nothing and its planted cases pass, `lint:check` is in order, and the coupling check has 0 violations.

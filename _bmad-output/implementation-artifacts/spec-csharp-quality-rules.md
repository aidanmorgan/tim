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
| 3, open | The task of the worker's `RunLoop` gets an owner that can await it. The C# gate refuses a discarded Task or ValueTask by its type, in place of the lint rule, and the two discards of `ContinueWith` are rewritten ([deferred work](deferred-work.md#run-loop-without-owner)) |
| 4 | Writable static state goes, with a rule that refuses it |
| 5 | Typed identities in place of the raw `ulong` ones of the memory layout |
| 6 | IDE0004 (casts that do nothing), if it runs in the build without false alarms |

# Blocking waits

- `NativeClient`, the browser that the tests stand in for, blocked in its constructor and its `Dispose`. It is now made with `await NativeClient.CreateAsync(…)` and is an `IAsyncDisposable` that keeps the task of the retirement and awaits it. About 185 uses in 28 files follow.
- Work that must be over when the call that started it returns goes through `Finished.Work` or `Finished.Value`. They never wait: work that is still under way fails the test there. The analyzer accepts a result that is read after `IsCompleted`, and refuses `.Result` and a wait without it.
- `EventRingProducerTests` runs its worker with `FinishedProcess.RunAsync`.
- `EditorCompletion` in `PalettePlacementTests` keeps the continuation that it starts, and its owner awaits it.
- `OwnedStart.RunAsync` starts something and ends what its caller owns if that fails. The web page starts its engine with it, and `NativeClient` its world. The start's failure is thrown as it was; if the end fails too, both are thrown, the start's first. It stands in the web host and the tests compile it from there, as they do its `RuntimeProviders.cs`: the Abstractions hold contracts only, and the coupling check lets the host use nothing else of the engine's. The disposal of `NativeClient` ends the client, the workers and the world, each whatever became of the one before.

# Tasks that nobody keeps

VSTHRD110 refuses a call whose task is dropped. The lint rule `no-dropped-task` refuses the same behind a discard, by name: a method that ends in `Async`, `Task.Run` and `Task.Factory.StartNew`, also behind `?.`, in either branch of a `? :` and before `ConfigureAwait`. A task that is only named in an argument is not meant. A task from a method with another name needs the type of the value and is not seen.

- `Workshop.Keep` is the one owner of what a press begins and nothing else waits for: the two lines, the overdue Cancel, and what the browser is asked while the page goes on. `Workshop.Unfinished` ends when all of it has. A task that failed stays in it, so its failure reaches whoever awaits it.
- The page is taken down by Godot in a method that cannot wait, so nothing awaits `Unfinished` there. The player sees a failure all the same: every one of these tasks catches its own, logs it and shows it on the status line (`HandlerFailed`). `CancelOverdueAsync` has its own way: it logs through `WorkshopUiFailure.Report` and shows the failure only as long as the player still waits for the overdue change.
- Each turn of the two lines stands behind a boundary of its own (`UnwaitedAsync`). If the page fails outside the press or the command itself, for instance while it draws its controls after the answer, that is reported, the turn is over, the press has its answer, and what waits behind it still gets its turn.
- A caller that only asks gets no task back: `AskToBuild`, `AskMachine`, `Wish` and `Join`. Whoever needs the answer has `Ask`, `AskToBuildAsync` or the `Answer` of the press or the wish. The order of the calls in `ToggleRun`, `CompletePointerEdit` and the lines is as it was.
- The tasks that had a place already keep it: `Startup`, `Choosing`, `Ticking`, `FineScroll`, the saves.
- `RootOnlyServer` in `IdentityTests` keeps its accept loop and awaits it when it is disposed.
- Two discards of `ContinueWith` stay for now, in `BrowserWorkshopClient` and `ChildProcess`: the continuation is itself what reads the failure. Commit 3 rewrites them.
- `CuriousContraptions.Simulation/Program.cs` drops `RunLoop` twice. The loop reports its own failure, and the repair changes the worker, so it is not part of this commit. It is open, as commit 3 of the table.

# Members without a use

`CSharpStaticGateTests.EveryMemberHasAUse` reads every recorded compile, so a use in any project, configuration or test counts. IDE0051 sees private members of one project only, and none of a type with unsafe code.

- Asked are methods, properties, fields and events. Not asked are constructors, indexers, operators, enum members and types.
- No use: an assignment to a field or an automatic property, also as the whole body of something that returns nothing or inside a tuple; a member's use of itself; a name in a comment.
- Not asked for a use: overrides, implementations of an interface, entry points, members that the page, native code, the runtime or xUnit calls by an attribute, the state of a record and of a type with a declared layout, and the names that the compiler calls by pattern (`GetEnumerator`, `Deconstruct` and the others in `CalledByTheCompiler`).
- `Add`, `Dispose` and `DisposeAsync` are asked. A collection initialiser, a `using` and a `foreach` use the one that the compiler binds: `await using` uses `DisposeAsync`, any other `using` uses `Dispose`. A collection expression counts as a use of every `Add` of its type, because the compiler does not tell which one it binds.
- It does not see two dead members that use each other, a type that only its own members use, or a member that only a test uses.
- A use of an implementation is a use of the interface's member. A class may keep the promise with a member that it inherits.
- A member is known by its assembly and its name, so two programs with a class of the same name do not hide each other's. A source that several projects compile needs a use in one of them.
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
| Tests | `NativeTestBoundary` (five texts), `NativeTestEnvironment.Source` and `CertificateBundle`, `NativeSceneFixture.Environment`, in `RowKernelPerformanceFixtures` `RestingGridSides`, `FairValidFromTick`, `FairMovingBodies`, `FairMovingSpeed`, and of its `FixtureRun` `Body` and `MovingFasterThan`, `HeldTransport.LastInputs`, `FakeLauncher.Start` |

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
- 2 January 2027, reviews of f11b53df: the informed one passed, the blind one failed the check for unused members (an assignment as a whole body, a promise kept by a derived class, two programs with the same names). Repaired with the merge of 6d17d89f; the same checks pass. They ran outside TestRound, so no saved run names their totals; the full round replaces them.
- 2 January 2027, second commit: VSTHRD110 named the 28 calls in `ui/` before their repair, and `no-dropped-task` the 10 discards in `ui/` and `IdentityTests`. After it both name none. The second reviews of f622e8fc had two points on the check for unused members, `a?.Member = x` and the exact `Dispose`, which are repaired here.
- 2 January 2027, reviews of cb3745f6 and 6caa325f: both passed, with one closing repair. A failure outside a press or a command left its line occupied for ever, and nobody heard of it; two tests showed that before the repair. `no-dropped-task` took `_ = cache?.Use(() => LoadAsync())?.Length` for a dropped task, and missed one in a branch of `? :` and one before `ConfigureAwait`; the planted cases showed all of that before the repair. The form that the review named, without the last `?.`, was accepted before too.
- 2 January 2027, check of that repair: one gap. A command whose failure could not be reported never had its answer, and a Run then held the line of presses. It is closed; its test showed the line held before.
- Still to run: the full round, the strict web build, the Chrome check, and the live playtest after the push.

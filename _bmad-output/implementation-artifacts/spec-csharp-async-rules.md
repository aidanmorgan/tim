---
title: 'The build refuses asynchronous code that nobody can await'
type: 'chore'
created: '2027-01-01'
status: 'in-progress'
baseline_commit: '79bf418b'
review_tier: 'one informed review'
---

# Contract

Owner, 31 December 2026: "we should never accept async void as it causes race conditions that are hard to diagnose", and "Don't plan rules, add them and ship them". The lint check reads the syntax only. An async lambda passed as an argument for an `Action`, or assigned to an `Action` declared elsewhere, needs types, so the build refuses it (VSTHRD101).

The package is Microsoft.VisualStudio.Threading.Analyzers 18.13.4, for the analyzers only. A rule goes on in the commit that brings its findings to zero, without a suppression or a list of excused files.

| Part | Rules |
|---|---|
| First, on main as `6342a2bb` | the asynchronous rules that are `warning` in `.editorconfig`, CA1851 and CA5392 |
| Second | IDE0040, IDE0251 and IDE0330 on; the free blocking waits repaired; `.claude/rules/csharp.md` |
| Third (`csharp-rules-2`), on main as `2390e466` | a test through `RunEngine` that the sampler is disposed before the header is written and that its failure is reported when the run fails (`573d5184`); IDE0031 and IDE1006 on; the free switches over enums (IDE0010, IDE0072); the free findings of CA1802, IDE0004 and IDE0062; names of enum values are read in one place, `ClosedSet`, and a lint rule refuses the raw calls |
| When the held files are free, with one full round | the findings under "What still holds a rule off"; IDE0004, IDE0010, IDE0044, IDE0062, IDE0072 and CA1802 go on, each in the commit that brings it to zero |

These parts are slices of their own. None of them has started:

The slice "Blocking waits and unkept tasks, whole" is [spec-csharp-quality-rules.md](spec-csharp-quality-rules.md): VSTHRD002 is on there, and VSTHRD110 follows in its second commit.

| Later slice | What it holds | Waits for |
|---|---|---|
| Blocking waits and unkept tasks, whole (owner: the implementer of this record) | VSTHRD002 and VSTHRD110 go on. VSTHRD110: 30 findings, 28 in `ui/` and 2 in `PalettePlacementTests`; the owner of a press keeps its task. VSTHRD002, held: `PalettePlacementTests` 840, 899, 912; `PressOrderTests` 461; `WorkshopHintTests` 44; `EventRingProducerTests` 751, 752. Free, but done together with them because they share their callers: `KeepingTests.Ended` 1269 and `WorkshopActivationAnimationTests.NativeClient` 842, 846, 847, 1126, which becomes `CreateAsync` and `await using` | `play-next` for the first three files, `random-machines` for `EventRingProducerTests` |
| Static state | `DeclaredPhysics` (`engine/gpu/DeclaredPhysics.cs` 19, 20) keeps the catalogue's physics in two writable statics: 78 uses in 26 files of the game, 410 in 111 test files. With it a guard test: a writable static stands only in the type that holds the program's entry point. That test also meets `PluginsCallback._initializer` (read by a callback from unmanaged code, so it needs a check in Chrome), `HollowContactQuery.searchDistances`, `ElementPortCatalogue` 301, `PuzzleCatalogue` 13 and `Harness.Passed` in `VerifyPolicy` | a time when few lanes are open, because it changes 137 files; `unused-csharp` for the two catalogues |
| Typed identities in the memory layout | about 50 lines that hand a raw `ulong` to `CompiledMemoryLayout` 114 to 121 and `CompiledRuntimeContracts` 174 to 181. The types exist already: `PrismaticConstraintId`, `RevoluteConstraintId`, `CompliantSurfaceId`, `MechanicalTransmissionId`. The other raw identities follow: `ActivationGraph` 20 and 71, `ScalarObservations`, `WorkshopSavePrevalidation`, `AirflowSceneValidation` 103, `PhysicsDeclarations` 671, `FluidContractValues` 13, `ElementMetadata` 11, `PartDefinition` 38 | `random-machines`, which changes the solver files that call the layout |

The rules that stay off have their reasons beside them in `.editorconfig`. IDE0370 stays off for good: it calls the `!` in `private PhysicsTickInputs _rowInputs = null!;` (`WorkshopPhysicsEngine.RowCapture.cs` 27) needless, and without it the compiler refuses the line (CS8625).

# What still holds a rule off

Until a rule is on, a new finding of it passes the build. Measured on the merge of `efb064f8` (unused-csharp) into `csharp-rules-2`. These are all findings that are left, except those of the later slices above:

| Rule | Places | Waits for |
|---|---|---|
| IDE0010, 2 | `Simulation/Rows/`: `BudgetResolver` 257, `FiniteWorkAdmission` 42 | the lanes that work in `Simulation/Rows/` |
| IDE0072, 9 | `Simulation/Rows/`: `DriveLedger` 52, `ExactRowSolver.Ascent` 122, `ExactRowSolver` 706, 850, 988, `IslandKernel` 385, `RowTable` 188, 200; `ui/WorkshopStrands.cs` 358 | the same, and the strand lanes |
| IDE0004, 76 | `PlacementPoseTests` 23, `CompoundMassAndRollingTests` 12, `VisibleSolidColliderTests` 11, `WeightTests` 8, `EventRingProducerTests` 6, `OrientationSensorTests` 5, `PressurePlateTests` 4, `WorkshopPhysicsEngineTests` 3, `DominoGuardTests` 2, `TrampolineTests` 2 | `random-machines` |
| IDE0044, 1 | `WorkshopPhysicsEngine.Airflow.cs` 54 | `random-machines` |
| IDE0062, 4 | `OrientationSensorTests` 321, `TrampolineTests` 865, `WeightTests` 170, `WorkshopPhysicsEngineTests` 19 | `random-machines` |
| CA1802, 2 | `TrampolineTests` 2114, `WeightTests` 304 | `random-machines` |
| VSTHRD110, 30 | 28 in `ui/`, 2 in `PalettePlacementTests` | the later slice "Blocking waits and unkept tasks, whole" |

IDE0010 and IDE0072 go on for the game and the tools only (owner): the test projects get `none` in their own sections.

# Blocking waits, second part

The tools await up to their entry points. Exit codes, output and the order of writes are as they were.

Two changes of behaviour, neither in the game:

- `ProcessSampler` of the E2eRunner. Disposal now waits for a sample that is still being read; the table read's own limit bounds that wait. A failure of a tick's sample other than a refused table read used to end the process. It now ends the sampling. The run's `sampler` header names it and says that `peakRssBytes` may be too low. A run that fails writes it to the error output instead, and the run's own error stays the one that is thrown.
- `FinishedProcess` of the game tests. A child is stopped whenever the wait for it ends early, by a cancelled test or a failed write as well as by the limit. Its output is read from the start, and its input counts towards the limit. A child that outlived the program cannot be stopped, but no longer holds the wait past the limit or the cancellation.

These waits remained after this slice; spec-csharp-quality-rules.md repairs them. The search, from the top of the tree:

```
rg -n 'GetAwaiter\(\)\.GetResult\(|\.Wait\(|WaitForExit\(|\bWaitAll\(|\bWaitAny\(|\bWaitOne\(|\.ReadToEnd\(|SpinUntil|SpinWait|\b(?!string|Path)\w+\.Join\(' -P tools CuriousContraptions.tests -g '*.cs'
```

`.Result` on a Task cannot be told from a property of that name by text. The compiler tells them apart: build with VSTHRD002 at `warning`. Every hit of both is in this table.

| Place | Why it waits |
|---|---|
| `EventRingProducerTests` 750 to 752, 849, 850; `PressOrderTests` 461; `WorkshopHintTests` 44; `PalettePlacementTests` 840, 899, 912, 1499 | held files |
| `KeepingTests` `Ended`, 1269 | part of the held `PalettePlacementTests` class, whose `InTurn` is synchronous |
| `WorkshopActivationAnimationTests.NativeClient` 842, 846, 847, 1126: constructor, `Dispose`, `DisposeClient` | about 185 uses in 28 files, some of them held. **Scheduled: the later slice "Blocking waits and unkept tasks, whole".** The repair is `CreateAsync` and `IAsyncDisposable`, with the retirement's Task kept and awaited there |
| `CSharpStaticGateTests.Run` 387 to 389 | lists the repository's files for `Files`, a static field from which other static fields are computed. A static initializer cannot await |
| `PartRegistryTests` 421 | deliberate, on an event and not on a Task: the test is about a finalizer that stands still |
| `PortableAnimationTests` 648, `worker.Join()` | deliberate: the test measures time and allocations on a thread of its own, which ends before the results are read. The Task that the thread runs is awaited, so its failure is seen |
| `TestRound.StandIn/Program.cs` 144, `Thread.SpinWait` | no wait for anything: it plays a test that burns processor time |
| `BenchReachTests` 213, `KeepingTests` 1168, `PalettePlacementTests` 6004 and 6092 | no wait: `Wait` of the tests' own clock (`PartLookTests`) moves its time on and returns |

# For the reviewer

- One file of our packages breaks VSTHRD101: `GodotTestFramework.cs` of 2dog.xunit, line 95. It is compiled from the package folder and cannot be changed here. Its lambda catches every failure itself. The rule is off for the files in the package folder only, through the list in `Directory.Build.targets` that CA1711 and CA1001 already used. VSTHRD200 stands in that list as well: it is off for this repository, but `.editorconfig` does not reach files outside it, and the package's own default is a warning.
- `CSharpStaticGateTests` requires the two analyzer assemblies in every compile, so the package cannot fall out unseen.
- `PluginsCallback.cs` names a search path because CA5392 asks for one. libgodot is linked into the page, and nothing is searched for.

# What the tests prove

| Test | Proves |
|---|---|
| `IdentityTests.AFinishedRunNamesTheFailureOfItsLastSampleInItsHeader` | a finished run disposes its sampler before it writes the header, which names the failure of the last sample |
| `IdentityTests.AFailedRunNamesTheFailureOfItsLastSampleInTheErrorOutput` | a failed run names that failure in the error output and throws its own error |
| `ClosedSetTests` | an enum value is read from its exact name only: no number, no list |
| `CSharpStaticGateTests` | the rules in `.editorconfig` are the pinned ones, and every compile receives them |
| `EnumMirrorTests`, `WireEnumMirrorTests` | the enums of the schema, of TypeScript and of C# have the same names and values |
| `PlayerWordsTests` | every refusal has a sentence for the player that shows no name from the code |
| `WorkshopUiFailureTests` | every reason of a refused edit has words, and a defect is logged whole |
| `PalettePlacementTests.ASwitchedOffButtonSaysWhy` | a button that is off says why |
| `PresentationRouteTests.NoHandleOfThePartChosenBeforeIsTaken` | a press before the next frame takes no handle of the part chosen before, whether the handles were hidden or chosen for another part |
| `PalettePlacementTests.ASecondPressInTheSameFrameTakesNoHandleThatIsGone` | two presses within one frame take no handle and report no failure |
| `BundleValidatorTests.AMisdeclaredGeometryBindingIsRefusedNamingItsField` | a target kind that is none of ours is refused with its field, and the other rules still run |
| `PalettePlacementTests.TheWordsAboutANumberGoWhileTheMachineStarts` | a click beside a part while the machine starts takes the words about its number away |

The last four failed before their repairs. In the two about handles a hidden handle was taken, and the page reported "Handles of the kind None cannot be dragged". `RotationGizmo.Show` now hides the handles until `Follow` has put them around the part chosen now. The two others are below.

# Switches that throw where they had answered

Three times a default that had answered became a throw that a caller can reach: `PartHandles.None`, `GeometryBindingValidation.Declared` and `Workshop.RunWords`. So every such place in `git diff cd1e31d8 b0c89806 -- '*.cs'` was looked at again, each with the question who can bring the value there. "Before" is what the code at `cd1e31d8` gave, read from it, and at `8eb0eeaa` for its files.

**Repaired**

| Place | Before | Who brings the value | Now |
|---|---|---|---|
| `RotationGizmo` handles, `PartHandles.None` | the handles chosen before were taken, with the words "Drag to turn. Shift snaps; Escape cancels." | two presses within one frame | hidden handles cannot be taken |
| `GeometryBindingValidation.Declared` | null, as its summary says | a package with a target kind that is none of ours; `Target` reports it, and the other rules then run on the same binding | null again, as `Collider or _`. This `_` is meant: the value is refused already, by `Target` |
| `Workshop.RunWords` | the words of a running machine, for every other phase | `SayWhereThingsStand`, new in `8eb0eeaa`: Run is pressed, a Motor is chosen before the machine answers (phase Starting), its speed cannot be read, and the player clicks beside it | the old words for every phase that we have; only a value that is none throws |

**Cannot be reached**

| Place | Before | Why not |
|---|---|---|
| `SignalTopology.Add` | "A level input takes exactly one source." | asked with the four values of its own `Refusal()` |
| `ClassifyPhysicalPublication` | false | `ValidateResponseHeader` refuses an undefined kind, phase, outcome or reason with a typed fault, when reading and when writing |
| `CanFaultCommand` | false | own command kind; the reason has passed `ValidateResult` |
| `AuthorityCommandPhase` | null | own commands only |
| `WorkshopSchedule.TransitionFor` | null | `DecodeCommand` refuses an unknown command first (`AnUnknownCommandKindIsATypedWireFault`) |
| `ScheduleControlHeader.ValidatePreparedEndpoint`, `ValidatePlaybackEndpoint` of the animation worker | Building; null | the callers ask `ClosedSet.IsDefined` first |
| `RowCapture.WriteRowImpulses` | nothing was written | keys of our own rows |
| `ActivationGraph.SensorId`, `AdmitsTerminal` | 0; false | own table of routes; `PortRoles.TryGetInput` |
| `ActivationNetwork.ContactClosed`, `Evaluate` | whether the node is latched; nothing happened, as there was no default | `Latched` and `Asserted` are named and still ask that, and `None` still does nothing; the constructor and `SignalBundleValidation` refuse an undefined state; fixed table of routes |
| `BrowserWorkshopClient`: `PrepareCommand`, `CanProduceCancelResult`, `IsTransientRefusal` | null; null, no phase; false | own commands, and no target to cancel still gives null; a phase that decoding has checked |
| `PuzzleDefinition.AdmitsSolutionSlot` | false | `Use()` gives three values, all named |
| `CurrentCatalogue.ParseMode` | false, and then the refusal "Planned mode value belongs to another dimension." | the value comes from a list of exact names; `Lifecycle` is one of them and is refused with the same words |
| `LifecycleContract`: `Decide`, `Expected`, `ExpectedFailure` | `InvalidMode` with the mode; unchanged, for the other two | checked at the start, or taken from the list of all values |
| `TestRound.StandIn`, the first switch | `Interrupt`, which threw for a class that it does not know | the caller keeps `First` and `Second` out, and the nine classes that interrupt are named and still go there |
| `VerifyPolicy`, the layers that a `Route` requires | `CommonLayers` | the two routes that had them are named; the argument is refused before, when it names no route |
| `RecordedRuns.Voids` | false | the reader takes names only; a damaged record is reported and not used |
| `RunWishes.PhaseOf`, `WishWords` | null, so an earlier wish or the drawn phase counts; null, so the line says nothing | both still null for a run control; a wish is Run, Reset, Pause, Resume, Step, a cut or a run control |
| `Workshop`, the words of a held handle | "Drag to turn. Shift snaps; Escape cancels." | since the first repair above a handle is taken only when it shows, and then it is one of the three |
| `Workshop.ReconcileCommittedUi`, the state | "MACHINE RUNNING" | `IsRuntimePhase` is asked before |
| `WorkshopKeeping`: `KeptState`, `SaveAnswer` | null; "did not save" | results of `MachineKeeper`, all named |
| `WorkshopRejectionWords.Stopped` | "Something went wrong" | the reason comes from a checked answer, and every reason is named |
| `BenchDrawing` | nothing was drawn | there are three kinds of `BenchPaint`, all named |

**Same result as before, written otherwise**: `BundleGeometry.With` (the validator catches the exception as it did), `OfReason` (the 23 named causes are the 23 rows of `ConnectionCauses.Ordered`), `WorkshopKeys.EditOf` and the two lookups in `VerifyPolicy`. `CommandServices.IsCanonical` still answers false. `OwnershipPolicy.RequireDeclared` is a new refusal and no default. `--route` of `VerifyPolicy` takes the exact name only; it took a number too.

**Only the message is new**, they threw before: `GeometryBindings.WithOffset`, `UiCurveValues`, `WorkshopScheduleInstallation`, `WorkshopPhysicsEngine.Chambers`, `MachinePart`, `MachineWorld.Gpu`, `Workbench`, `AuthoredInstanceTemplate.Boolean`, `BrowserWorkshopClient.Schedule` and `.Ui`, `MaterialQueryWorkspace`, `PhysicsDeclarations`, `SupplyAdmission`, `WorkshopSaveCodec`, `WorkshopSimulation`, `WorkshopUi`, `WorkshopWireFlatBuffers.Observation`, `CapabilityInputs`, `LessonFixtures`, `OwnershipOracles`, `Ownership/Program`, `WorkshopBenchPlacement`, `WorkshopRejectionWords` (`Of`, `OfMachine`, `NotBuilt`), `StandIn.Interrupt`, `GasCouplingDomain`.

**Why the classes missed it.** The round on `b0c89806` found `Declared`. `CuriousContraptions.Bundle` had changed, but the 34 classes before it were chosen by hand, and its test project, `tools/BundleElements.Tests`, was not among them. In a slice without a full round the classes now come from the changed projects: every class of the test projects `BundleElements.Tests`, `E2eRunner.Tests` and `Coverage.Tests`, and in `CuriousContraptions.tests` every class in a file that changed or that names a type declared in a changed file.

# The maintainability gate

The longer switches of the third part took five members past the gate's limits. The repairs change no behaviour: `RunFaulty` and `Interrupt` in `TestRound.StandIn` and `WriteRowImpulses` in `WorkshopPhysicsEngine.RowCapture.cs` name the values that share an arm in one `or` pattern, and `SourceInventory.CollectDeclarations` and `Main` of `tools/LifecycleContract` each gave a part to a method of its own.

# Open fault: a test process crashed on the finalizer thread

It happened once, on 1 January 2027. What is and is not shown stands in `deferred-work.md`, "A bench test fails now and then on two errors of Godot's test renderer". No line of the second part changes who makes, holds or frees a Godot object, or when. If the crash comes again, run that process's tests in turns on this branch and on `166a20c4`.

Another crash refused the first attempt to commit `573d5184`. It is not this one, and has its own entry there: "A commit check failed once because a `dotnet` process crashed after the last gate test".

# Findings that the second part starts from

Measured at `79bf418b`. Lines move; the files are the guide.

**Held**: in `ui/`, `Simulation/Rows/`, `PalettePlacementTests`, or a file that `random-machines`, `cylinder-extent`, `rope-lined-up` or `play-next` changed then. `rope-lined-up` is merged; `rope-level-pulley` and `rope-sag-sideways` are open since.

| Rule | Places |
|---|---|
| VSTHRD110, 31 | `CuriousContraptions.tests/PalettePlacementTests.cs` 1497, 4016; `ui/Workshop.cs` 581, 582, 593, 727, 753, 944, 999; `ui/WorkshopAtmosphere.cs` 32; `ui/WorkshopConfiguration.cs` 114; `ui/WorkshopConnections.cs` 92; `ui/WorkshopGpu.cs` 63, 222; `ui/WorkshopGuidance.cs` 71, 72, 73, 77, 78, 94, 148, 149, 710; `ui/WorkshopKeeping.cs` 195; `ui/WorkshopNumbers.cs` 283; `ui/WorkshopPresses.cs` 56, 64; `ui/WorkshopPuzzle.cs` 14; `ui/WorkshopRunCommands.cs` 168; `ui/WorkshopSaves.cs` 192; `ui/WorkshopStrands.cs` 312 |
| VSTHRD002, 5 | `CuriousContraptions.tests/EventRingProducerTests.cs` 751, 752; `CuriousContraptions.tests/PalettePlacementTests.cs` 840, 899, 912 |
| IDE0004, 78 | `CuriousContraptions.tests/CompoundMassAndRollingTests.cs` 537 (3), 538 (4), 921 (2), 1009, 1048, 1050; `CuriousContraptions.tests/DominoGuardTests.cs` 10, 23; `CuriousContraptions.tests/EventRingProducerTests.cs` 16, 286, 522, 523, 576 (2); `CuriousContraptions.tests/OrientationSensorTests.cs` 79, 89, 317, 324, 329; `CuriousContraptions.tests/PlacementPoseTests.cs` 42 (3), 140 (7), 153, 204, 213 (7), 257, 333, 357, 605; `CuriousContraptions.tests/PressurePlateTests.cs` 536, 640, 641, 642; `CuriousContraptions.tests/TrampolineTests.cs` 564, 926; `CuriousContraptions.tests/VisibleSolidColliderTests.cs` 1010 (7), 1183 (4); `CuriousContraptions.tests/WeightTests.cs` 313 (2), 633 (3), 640 (3); `CuriousContraptions.tests/WorkshopIntegrationHarnessTests.cs` 14; `CuriousContraptions.tests/WorkshopPhysicsEngineTests.cs` 225, 750, 752; `ui/WorkshopGuidance.cs` 211 |
| IDE0010, 12 | `CuriousContraptions.Simulation/Rows/BudgetResolver.cs` 257; `CuriousContraptions.Simulation/Rows/FiniteWorkAdmission.cs` 42; `CuriousContraptions.tests/PalettePlacementTests.cs` 920, 2215, 4438, 4611, 4645; `CuriousContraptions.tests/PresentationRouteTests.cs` 316, 876; `ui/BenchDrawing.cs` 204; `ui/SwipeList.cs` 50; `ui/Workshop.cs` 578 |
| IDE0031, 3 | `ui/Workshop.cs` 208, 209; `ui/WorkshopGuidance.cs` 390 |
| IDE0044, 1 | `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Airflow.cs` 65 |
| IDE0062, 6 | `CuriousContraptions.tests/OrientationSensorTests.cs` 321; `CuriousContraptions.tests/RopeTests.cs` 1044, 1094; `CuriousContraptions.tests/TrampolineTests.cs` 865; `CuriousContraptions.tests/WeightTests.cs` 170; `CuriousContraptions.tests/WorkshopPhysicsEngineTests.cs` 19 |
| IDE0072, 47 | `CuriousContraptions.Simulation/Rows/DriveLedger.cs` 52; `CuriousContraptions.Simulation/Rows/ExactRowSolver.Ascent.cs` 122; `CuriousContraptions.Simulation/Rows/ExactRowSolver.cs` 706, 850, 988; `CuriousContraptions.Simulation/Rows/IslandKernel.cs` 385; `CuriousContraptions.Simulation/Rows/RowTable.cs` 188, 200; `CuriousContraptions.tests/CompoundMassAndRollingTests.cs` 126; `CuriousContraptions.tests/FrameBeforeAnAnswerTests.cs` 31; `CuriousContraptions.tests/PalettePlacementTests.cs` 3168, 3176, 3558, 6403, 6415; `CuriousContraptions.tests/PlacementPoseTests.cs` 635; `CuriousContraptions.tests/PresentationRouteTests.cs` 90, 100, 452, 865, 1228, 1341, 1817, 2344, 2350, 2409, 3118; `CuriousContraptions.tests/TrampolineTests.cs` 178, 300; `CuriousContraptions.tests/VisibleSolidColliderTests.cs` 595, 740, 763; `CuriousContraptions.tests/WeightTests.cs` 598; `ui/RunWishes.cs` 53; `ui/Workshop.cs` 608, 870, 880; `ui/WorkshopBenchPlacement.cs` 21; `ui/WorkshopKeeping.cs` 121, 290; `ui/WorkshopRejectionWords.cs` 57, 75, 99, 108, 131; `ui/WorkshopRunCommands.cs` 116; `ui/WorkshopStrands.cs` 356 |
| IDE0370, 8 | `CuriousContraptions.tests/PresentationRouteTests.cs` 2882; `CuriousContraptions.tests/PressurePlateTests.cs` 94 (2); `CuriousContraptions.tests/VisibleSolidColliderTests.cs` 1337, 1424; `CuriousContraptions.tests/WorkshopPhysicsLawSensorWorkTests.cs` 130; `ui/RotationGizmo.cs` 216; `ui/Workshop.cs` 478 |
| IDE1006, 1 | `ui/Workshop.cs` 56 |
| CA1802, 2 | `CuriousContraptions.tests/TrampolineTests.cs` 2114; `CuriousContraptions.tests/WeightTests.cs` 304 |

VSTHRD110 does not see `_ = ServeAsync()` in `Join` (`ui/WorkshopPresses.cs`) or `_ = ServeWishesAsync()` in `RunAsync` (`ui/WorkshopRunCommands.cs`). They are the same fault: the owner of the press keeps the task. Look also at `ui/WorkshopRunCommands.cs` 48, 213, 215; `ui/WorkshopConfiguration.cs` 151; `ui/WorkshopSaves.cs` 133; `ui/Workshop.cs` 1004; `ui/WorkshopKeeping.cs` 45.

`play-next` had uncommitted work when this was measured, so these are counted as free below but are held too: VSTHRD002 `PressOrderTests` 461, `WorkshopHintTests` 44; IDE0004 `WorkshopHintTests` 82, 116, 238, 249; IDE0010 `CSharpStaticGateTests` 1149, 1874, `WaitingPressTests` 71; IDE0072 `PressOrderTests` 112, `engine/Workbench.cs` 18; IDE0370 `EditBetweenFramesTests` 169; CA1802 `WorkshopHintTests` 35.

**Free**, as findings / files: VSTHRD002 36/18, IDE0004 244/69, IDE0010 55/39, IDE0031 2/1, IDE0040 224/7, IDE0044 19/3, IDE0062 69/58, IDE0072 169/94, IDE0251 2/2, IDE0330 2/2, IDE0370 59/30, IDE1006 1/1, CA1802 4/2. IDE0251 and IDE0330 are in `engine/gpu/` only, and IDE0040 in `tools/` only.

- IDE0072 and IDE0010: each value that is named gets exactly what the discard arm gives today. A value that was really forgotten is a change of behaviour and gets its own test.
- VSTHRD002 in `PressOrderTests` 461 and `RunCommandOrderTests` 670: awaiting may let posted work run in between. Assert that the task has ended, then await it.

# Checks

- Planted in a scratch copy, in the test project, which also compiles the package's file: an async lambda passed as an argument for an `Action`, and one assigned to an `Action` of another class. The build refused both with VSTHRD101 and reported nothing else. The control, the same lambda for a `Func<Task>`, passed.
- On the merge of 49272c4d into `csharp-rules-2`, before its commit: the five strict builds without a warning; the maintainability gate with 0 violations; `tools/LifecycleContract` with 474 checks and 0 failures; 34 affected test classes with 2,872 passed, 0 failed, 0 skipped (2,362 in 16 classes of `CuriousContraptions.tests`, 416 in 14 of `tools/E2eRunner.Tests`, 94 in 4 of `tools/Coverage.Tests`); the policy harness with 78 passed. The rules found one line in main's new code, `ui/WorkshopNumbers.cs` 331 (IDE0031), and it is repaired.
- On the merge of e86f6088, before its commit: the strict builds without a warning; the maintainability gate with 0 violations; `tools/LifecycleContract` with 474 checks and 0 failures; the policy harness with 78 passed. The rules found nothing in the code of 8eb0eeaa and e86f6088; the one place that needed work was the merge conflict in `ui/WorkshopNumbers.cs`, which took main's text.
- Five classes ran on that merge, with 1,678 passed, 0 failed, 0 skipped: `BundleValidatorTests` (86), and `PalettePlacementTests`, `PresentationRouteTests`, `CSharpStaticGateTests` and `WireSchemaGuards` (1,592 together). They hold the new and repaired cases and the gates that read the compiler logs. No other class ran before the commit. The full round on the commit covers the rest, and the slice is not ready to push without it.
- The full round on `2390e466`, run by the coordinator (run `20270101T215120.4697700Z-a9916bd5`): 13,660 passed (12,291 + 451 + 142 + 748 + 28), 0 failed, 0 skipped, no pass reused. 13 browser tests are deferred.
- On `2390e466`, locally: the Release publish ended without a warning or a crash of Godot, and the pack check passed on the `godot.pck` that the publish writes.
- In Chrome, against that local build, with no error or warning in the console:
  - the smoke playtest, 5 of 5;
  - the handles of Move, Turn and Resize, 14 of 14: they show on the part, can be dragged, and are gone when another part is chosen. A second press straight after that choice took no handle in five tries of each kind. The presses were sent without a pause; that they fell into one frame was not measured;
  - a speed that cannot be read, typed early in a Run, 5 of 5: the line names the range, and after a click beside the part it speaks of the Run again. The machine was already running by then: it starts in less than 0.1 s, and the script needed 0.7 s to type. So Chrome did not show the same path while the machine still starts.

  Before these passes the handles script failed once and the other script twice. The faults were in the scripts, which read too small a part of the panel and missed a single digit; the pictures showed the game right each time. No file of the tree changed.

# Approval and publication

As the coordinator reported them on 2 January 2027: the blind review passed, the informed review gave SnapshotApproval, and the review of the unused members (`spec-unused-csharp.md`) passed, all for `2390e466`. GitHub Pages deployed that commit (run 53208995886, build mark 639344411677205181).

The coordinator played the live page on 2 January 2027, in Chrome through Playwright and with a person's controls only: the playtest passed 28 of 28 at about 60 frames a second, without a console error, and the handles of Move, Turn and Resize passed 14 of 14. **The third part is published and its live playtest passed.**

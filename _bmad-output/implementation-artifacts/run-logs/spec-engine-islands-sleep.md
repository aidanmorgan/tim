# Run log: engine-islands-sleep

Append-only run log of [the contract](../spec-engine-islands-sleep.md).

## E1 — entry and planning (20 December 2026, planner)

- Launched by the coordinator in worktree `.claude/worktrees/lane-tqc-b`. The worktree was clean on branch `engine-spatial-queries`; after `git fetch`, `git switch -c engine-islands-sleep origin/main` at `312d9ad93b9148e54a8e33b7a9cff939d1493c25` (the ENGINE-SPATIAL-QUERIES receipt). Planning only; no source edited.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): dotnet 10.0.403.
- `--bmad-check --route Auto` at entry: structural findings 0; semantic layers required for the engine tier (blind hunter, edge-case hunter, intent alignment).
- Sibling contracts read for overlap: ENGINE-CONTACT-OBSERVATIONS (`design-solver-docs` worktree, `spec-engine-contact-observations.md`) and ENGINE-SENSOR-VOLUMES (`lane-basketball-seam-flush` worktree, `spec-engine-sensor-volumes.md`). Sensor volumes lists "waking sleepers on region entry" as this story's.
- One planning advisor pass before writing: airflow probe, Save/Load scope, `atTarget` readers, `HoldsAwake` keyed on row data, D6 as a ruling, cuts as rulings, stack-test rewrite, "persistent link tables survive" mapped (S14).

## Capability probe

Anchors are line numbers on `312d9ad9`; the contract cites symbols.

**List 1 — capabilities.**

| Capability | Symbol | Status | Test through a Run |
|---|---|---|---|
| Island DSU | `Rows/IslandPartition.cs` `Partition` | present: bodies without rows get no island; no sleep | every lesson |
| Row passes per island | `Rows/SubstepPasses.cs` `Push`, `Finish` | present | every lesson |
| Warm store | `Rows/RowWarmStore.cs` | present: `RowWarmState` has no λ for exact rows; Coulomb blocks keep impulses | `RowKernel*` tests |
| Integration | `WorkshopPhysicsEngine.IntegrateBodies` | present: loops every dynamic body | every lesson |
| Prismatic position servo | `Rows/ServoCommands.cs` `Begin` `:67–76` | present, narrower: memoryless `atTarget` within `ActuatorStopSlopMetres`; v = sign(d)·min(v_max, √(2a\|d\|), \|d\|/h) even at the target; no hysteresis, no Run-start rule | `DeclaredPrismaticDriveTests`, `LinearPusherTests` |
| Prismatic target command | `PhysicsTickInputs.PrismaticCommands` | Hold/Positive/Negative selection only; no runtime target value | `LinearPusherTests` |
| Revolute velocity drive target | `RunControlLane.RevoluteDriveTarget`; `Supply.cs` `PrepareTickSupply` writes `RevoluteDriveTargetSpeedOffset` | present | `MotorTests` |
| Source enable | `RunControlLane.SourceEnable` | present | `MotorTests`, airflow tests |
| Free airflow jet | `RowAirflow.cs` `RowAirflowStep` `:60`: `ImpulseJacobian(...).Apply(1f)` per non-capture branch | present as a direct L2S impulse, so the load-change measurement sees it | `AirflowGeneralityTests` |
| Rotary capture | `RotaryAirflow.cs`; a `Declared` row toward Ω (§5.3) | present | `RotaryCaptureRowTests`, `RotaryAirflowRuntimeTests` |
| `Declared` row c = 0, v_T ≠ 0 | `RowSourceIntake` via the test `RowSourceOverride` | only through the test interface; springs declare v_T = 0 | `RowSourceIntakeTests` |
| `DrivenSurface` | `SimDrivenSurface`; friction targets in contact assembly | present | conveyor tests |
| Tensile span and cut | `ApplyCuts` `:293` | present | `RopeTests` |
| Retention release | `Requests.cs` `ReleaseRetention` | present | retention tests |
| Finite-work admission | `FiniteWork.cs` `AdmitFiniteWork` `:62` | present | `FiniteWorkActuatorRowTests` |
| Gas mass and shape edits | `Gas.cs` `RefreshInventoryMasses` `:67`, `RefreshGasShapes` `:88` (in place) | present; the one channel is ENGINE-STATE-DELTAS | gas tests |
| Ambient loads | `Gas.cs` `ApplyAmbientLoads` `:106` | per-body acceleration, gas-fraction scaled; not a run-time switch | gas tests |
| Contact load sensor | `ContactLoadSensorDeclaration.cs` | present (order 2 rewrites its reading) | contact load sensor tests |
| Zero body gravity | `PhysicsDeclarationValues` | fixtures may declare 0..16 m/s² | law tests |
| Body record tail | `PhysicsGpuAbi` `BodyBytes` 160, padding 152..160 | 8 free bytes | — |
| Prismatic record tail | `PhysicsGpuAbi.Constraints` `PrismaticBytes` 224, padding 204..224 | 20 free bytes | — |
| Body wire | `PhysicsBodyWire` 96 bytes, padding 84..96 | present | `WireConformanceTests` |

**List 2 — absent.** Sleep state, timer, `WakeRequest`; prismatic arrival; the revolute position drive (ENGINE-JOINT-KINDS); any `ExternalImpulse` producer (ENGINE-IGNITION-BLAST); force regions (ENGINE-FIELD-FORCE); fracture holds; a mid-Run save (commands: Pause, Resume; saves are of the authored scene).

**List 3 — `ActuatorStopSlopMetres` readers (0.5 mm).** `ServoCommands.cs:67–71` (replaced by arrival, D9); `SimPrismaticRetention.cs:30, 70, 100, 104`; `PhysicsGpuAbi.Retention.cs:23, 80`; `PrismaticRetentionValidation.cs:53`; `WorkshopGpuDevice.cs:319, 321`; `PhysicsPresentationRead.cs:16–17`; tests `DeclaredPrismaticDriveTests`, `LinearPusherTests`, `WoundSpringContractTests`. Only the servo's use changes; the others keep it as the stop slop.

**List 4 — existing rest and stack tests.** `WorkshopPhysicsLawRestitutionTests.StacksStopBouncingAndStayWithinTheRestingEnvelope` (rewritten as S1); `StackedContactSolveTests.AFallingCylinderLandsOnARestingBoxAndTheStackSettles`; `RowKernelRestRunTests` creep tests (`ACubeRestingNearALedgesEdgeStaysWithinCreep`, `ABoxAtRestOnARampWithinItsFrictionAngleStaysWithinCreep`, the light-under-heavy ramp case, the flush light cube, the five-link chain, the knob on its stop). Each is re-run under AC3.

## Overlap with the in-flight lanes

Files shared with ENGINE-CONTACT-OBSERVATIONS and ENGINE-SENSOR-VOLUMES are listed in the contract's Concurrency. Rule: start from main after the first of them publishes, merge main once after the second, regenerate the wire bindings from the merged schema, full round and approval on the merged SHA.

## Rulings requested

R1–R6 in the contract's Design Notes. Sprint key `engine-islands-sleep` left at `backlog` pending the coordinator's planning Scoped Pass.

## E2 — closing advisor pass (20 December 2026, planner)

- First commit `e728960c` (hook passed: C# gate build, CheckStagedTests 151 passed, 0 skipped). The closing advisor pass found six gaps, all repaired in the contract (Spec Change Log entry 2): active-drive gating in D2 (`JointRowAssembly` emits the revolute drive row only while supplied; the prismatic only while `MotorActive`); S2's capture outcome; S14 re-read from `epics.md:4570` ("thermal links, sensor occupancy"); new S17 (gas shape/mass) and S18 (topology) rows; S1 keeps the restitution assertion; S3 mapping and D7 timing.
- Probes: `rg` over `*.ts` found no world body stride mirror (`cat-062b.test.ts` `instanceBytes = 160` is a render instance size); `WorkshopPoseRing.BodyBytes` is 64 and separate; C# readers use `PhysicsGpuAbi.BodyBytes`. No "link table" phrase in `docs/design`.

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

## E3 — implementation, pre-token (20 December 2026, implementer)

Base `312d9ad9`. Group 1 (L5 DSU and sleep, `HoldsAwake`, D9 arrival, body sleep lanes, S16) and the wake producers are written; the wire field and committed read (D13) wait for the merge.

**Deviations from the contract (engine design delegated):**
- `RowTable.HoldsAwake(r)` is a method derived from each row's softness, bound, pass and target, not a stored column (one rule, fewer merge files).
- A `HoldsAwake` row also wakes a sleeping component. An asleep island holds no such row, so a drive start, a finite-work release and a `DrivenSurface` start wake through their rows without separate producers.
- Gas shape and integrity wakes read the last substep's contacts of the changed collider, not a spatial query (D8).
- L8's late wakes (cut, release) are carried to the next tick's partition by `CarryLateWakes`.
- A revolute drive's supply or target change is detected against its committed lanes; a prismatic drive's command, supply, hold or motor change wakes in `ServoCommands.Begin`.
- The body's asleep substep lane counts 0 until the reference load is recorded, then 1 (validated ≤ 1). Renamed `SleepSubsteps` (the element-free scan reads "Counter" as an element word).
- `IslandSleep.CountPush`: an awake body whose Push velocity reaches a threshold restarts its count. Push moves a pose and commits no speed, so without it a body pushed out of an overlap could fall asleep mid-correction (failure seen in run 1: lessons `wind_then_release`, `saved_for_later` and the cannon suite; all pass after it, run 2).

**AC3 test changes (each a body below the sleep thresholds for 0.5 s; §5.3 sleeps it):**
- `WorkshopPhysicsLawCylinderTests.FreeAngularMotionComposesInWorldSpace`, `RepresentableTinyFreeSpinAdvancesFromIdentityWithoutASpeedCutoff`, `GenuineSlowMotionRemainsMotionAcrossTheRestCriterion`: a free body at 10⁻³⁰ to 10⁻³ rad/s or m/s sleeps after 0.5 s. Each is observed over the awake window (0.5 s less one tick); the slow-motion intervals are v·t within the same 5 µm floor.
- `WorkshopPhysicsLawFrictionTests.FiniteTwistStops…`: the slow spin moves from 0.02 rad/s, the sleep spin threshold itself, which rounding takes below the threshold on the frictionless line support, to 0.04 rad/s.
- `RedundantRowFitTests` (the conflicting-joints helper and the coupling Run): an asleep island is not solved, so it reports no residual; the residual is read on the last tick the box is awake.
- `SubstepPassesTests.ABoxWhoseClippedFeaturesAlternate…`: the box sleeps on its incline and its features stop changing. The precondition and the slide are read over the awake substeps; the slide bound is half the cold-restart slide over the changes counted (defect-derived), and the box must end asleep.

**Finding F1 (blocking, for a ruling): a steady unbalanced load freezes a free body.** `RotaryCaptureRowTests.ACartMountedSourcesRecoilStartsOneSubstepAfterItsJet` (four rows) and `ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart` (held 0, two rows), and `AirflowRuntimeTests.SmallContinuousPaymentsDoNotMateriallyShortenFiniteOperation` (payable row) fail. A 100 kg cart pushed by a 2 N or 1.2 N jet (0.02 or 0.012 m/s²) and a 1 kg cargo pushed by 0.1 mN stay below 0.01 m/s for 0.5 s, fall asleep with velocity zeroed, and D7 records the same steady load as the reference, so they never wake (cart momentum reads 0 at 1 s). In the airflow Run the store keeps paying the jet after the cargo sleeps (its payment assertions pass, its motion assertions fail), so a sleeping body is charged for impulses the sleep discards. This follows §5.3 as written ("a steady L2S load does not keep a body awake"; quiet is velocity-only); S7 needs a balanced jet-held sphere to sleep, so the fix is a balanced-versus-unbalanced discriminator, a design change. Candidates: (a) quiet also requires the body's unbalanced acceleration, its L2S load plus its rows' impulses over the substep, to be small: |a|·0.5 s < 0.01 m/s; (b) a sleeping body accumulates the velocity its L2S load and held row impulses would give it and wakes when that reaches 0.01 m/s (a balanced stack accumulates only solver residual). No lesson outcome or causal order changed. The tests are unchanged.

**Runs.** Run 1 (full, stale build before the producers): 100 failed, 8405 passed, 0 skipped; the C# static-gate, float-guard and wire-schema guards need `CSHARP_STATIC_GATE_BINLOGS` (the full round's compiler logs), not a code change. Run 2 (run 1's failing classes, current build): 26 failed. Run 3 (the affected classes after the changes above): 7 failed, all F1. Run 4 (full, at `a34c4c36`): 20 failed, 8487 passed, 0 skipped: the 7 F1 rows and 13 static-gate guards awaiting the compiler logs.

**New tests (run 5: 16 passed).** `IslandSleepTests`: S1 control (a lone box sleeps and holds still), S3a with its control (a new drive target wakes; a re-sent 0 rad/s does not), S3b with its control (a supply opening wakes), S4 (a 0.01 rad/s drive keeps its island awake), S8 (a struck sleeping box wakes and keeps the pair's momentum), S9 (0.012 m/s stays awake, 0.008 m/s sleeps), S10 (mass ratio 2,048 as 1,024 kg on 0.5 kg, the admitted mass limit, and the 2 : 1 control), S13 (a cut span wakes its weight; the uncut control stays asleep). `PositionDriveArrivalTests`: S5's travel–arrive–sleep row and its Run-start boundary (0.4 mm arrived, 0.75 mm travelling). `LawWorld.Step` gains an `edit` of each tick's inputs (a run control). Still to write: S2, S3c–e, S4's surface and capture rows and Declared control, S5's disturbance, Directional, re-command and Reset rows, S7 (waits on F1), S11, S12, S14, S15, S17, S18; and the wire field and committed read (D13) at the merge. S5 reads the drive record's arrival lane until the committed prismatic read gains `DriveArrival` with the wire.

## E4 — F1 ruling: a_q measurement, STOP (20 December 2026, implementer)

The coordinator's F1 ruling: quiet also requires a balanced load, meaning a net unbalanced acceleration (the substep's Δv/h from gravity, L2S loads and row impulses) below a_q. The sleeping body accumulates instead of discarding. a_q must sit with clear margin between the balanced residual and the smallest unbalanced acceleration the tests require. If there is no gap, STOP and report.

**The binding unbalanced row is the airflow cargo, not the cart.** `SmallContinuousPayments` pushes a 1 kg cargo with 0.1 mN, 1·10⁻⁴ m/s², and needs it past 4 mm and above 0.0009 m/s at 10 s. With a_q ≥ 1·10⁻⁴ it sleeps at 0.5 s, and accumulation reaches 0.01 m/s only after about 100 s, so the row fails. The half-gap rule therefore needs balanced scenes clearly below about 5·10⁻⁵ m/s².

**Measured.** A scratch probe ran production Runs and read each awake body's substep-start velocity at every substep through `RowAssembled`. It was deleted after this entry; raw output is in `.tools/engine-islands-sleep-evidence/probe2.log`–`probe5.log`. Scenes: the lone box; the 12 S1 stacks (e ∈ {0, 0.3, 0.6} × gap {0.5, 2} mm × offset {0, 10} mm); the 15° incline box; a 0.1 kg sphere held against a static ceiling by a 2 N jet (S7's balanced case); the 0.1 mN cargo. Each value is over the 0.5 s quiet window that ended in sleep under the current rule.

| Quantity | Largest balanced value (scene) | Cargo | Gap |
|---|---|---|---|
| Per-substep \|Δv\|/h (the ruling's quantity) | 4.24 m/s² (stack e0.6 gap 0.5 mm off 0, top box); incline box 2.2 m/s²; α up to 1.94 rad/s² (stack e0.6 gap 2 mm off 10 mm) | 1.0·10⁻⁴ | none: balanced is 4·10⁴ × the cargo |
| Window drift max \|v − v_start\|/0.5 s | 1.96·10⁻² m/s² (settling from just under 0.01 m/s to rest) | 1.0·10⁻⁴ | none |
| Mean over the window's last 0.25 s, \|v_end − v_start\|/0.25 s | 1.2·10⁻⁴ m/s² (stack e0.6 gap 2 mm off 10 mm, top box) | 1.0·10⁻⁴ | none |
| Speed growth over the last 0.25 s, (\|v_end\| − \|v_start\|)/0.25 s | +1.4·10⁻⁶ m/s² (stack e0.6 gap 0.5 mm off 10 mm); others ≤ 0 | +1.0·10⁻⁴ | about 70× |
| Largest speed growth within the last 0.25 s | 6.1·10⁻⁵ m/s² | 1.0·10⁻⁴ | 1.6×, not clear margin |

The jet-held sphere and the lone box read at most 1.8·10⁻⁶ m/s² per substep, so they are not where the spikes come from. The spikes come from the soft-contact limit cycle and from rocking e = 0.6 stacks that are still settling when they enter sleep.

**STOP.** There is no gap for the ruling's quantity: the balanced per-substep maximum, 4.24 m/s², is 4·10⁴ × the cargo's 1·10⁻⁴. It also fails with a window. No a_q was chosen and no production code was changed.

**Proposal for a ruling (not adopted):** a speed-growth discriminator. Quiet requires the body's net speed growth over the window's final 0.25 s, (|v_end| − |v_start|)/0.25 s, to be below a_q = 1·10⁻⁵ m/s². That is about 7× above the balanced +1.4·10⁻⁶ and 10× below the cargo's 1·10⁻⁴.
- It separates decelerating settling bodies (growth ≤ 0) from accelerating, unbalanced ones.
- The angular side measured ≤ 9·10⁻⁶ rad/s² balanced.
- It needs a per-body velocity 0.25 s back in the committed world record, a stride question beyond R6, or an equivalent running estimate.
- The accumulator (rule 2) still needs the held-λ check: the held λ also carries the last awake substep's correction. That is unmeasured until rule 2 is built.

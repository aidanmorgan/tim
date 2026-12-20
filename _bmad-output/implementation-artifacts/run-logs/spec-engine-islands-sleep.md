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
- Cut and release wakes were requested at tick start; a later carry of late requests (`CarryLateWakes`) was dead code once every request was written before the partition's mark, and E8 deletes it. (Corrected in E8: this line first said L8's late wakes were carried to the next tick, which no producer needed.)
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

## E5 — final F1 ruling: rule 1 built; D7 catalogue check STOP (20 December 2026, implementer)

**Rule 1 built** (spec D6, Spec Change Log entry 4; Physics Core §5.3 updated). `IslandSleep.QuietSubsteps` records |v| and |ω| at the substep start when the quiet count reaches 120. At 240 it requires each to have grown by less than a_q = 1·10⁻⁵ per second over the 0.25 s, else the count restarts. Every restart clears the record: `CountPush`, `FallAsleep`, `Wake` and `CarryLateWakes` all do.

The record uses the body's last 8 bytes, two f32 lanes: `BodySleepMidSpeedOffset` 184 and `BodySleepMidSpinOffset` 188. The stride stays 192 and `BodyPaddingOffset` is gone.

The validators changed with it:
- A static body's lanes 152..192 must be zero.
- A dynamic body's midpoint lanes must be finite, non-negative, and zero while asleep.
- The immutable-tail comparison of dynamic bodies was removed, because that tail is now L5 state.

`WorkshopWireTests` changes:
- The body-tail padding cases became `StaticSleepLanes`.
- New: `DynamicSleepLanesRefuseValuesL5CannotWrite`, 7 rows.

**Deviation to acknowledge.** A body that stays awake at a full window, held by a `HoldsAwake` row or by an awake partner, keeps comparing against its midpoint record from 120. The ruling says "compare at 240". The stale comparison spans more than 0.25 s but still divides by 0.25 s, so it can only restart a body sooner, never later. It never makes a body sleep sooner.

**New rows** (`IslandSleepTests`), all passing:
- (iii) `ASteadyAccelerationJustUnderTheGrowthBoundSleepsAndJustOverItDoesNot`: a free 1 kg box at 0.9·10⁻⁵ m/s² sleeps; at 1.1·10⁻⁵ it stays awake for 5 s and reaches over half of a·t.
  - The row asserts speed, not travel. At 5 m from the origin, one substep's 0.1 µm move is below the f32 pose resolution, so travel over 5 s reads 0 (observed).
  - That rounding is not a gameplay defect at these speeds: the velocity keeps growing, and the pose moves once a step exceeds half an ulp.
- (i) `ACargoUnderAnUnbalancedLoadAboveTheGrowthBoundNeverSleeps`: a 1 kg ball in zero gravity under a 0.03 mN jet (3·a_q) is awake for 10 s and travels over 0.75 mm.
- (ii) `ABallHeldAgainstACeilingByItsJetSleeps`: S7's 0.1 kg ball held by a 2 N jet sleeps within the guard and holds still.

**Runs.**
- Affected classes (`RotaryCaptureRowTests`, `AirflowRuntimeTests`, `IslandSleepTests`, `PositionDriveArrivalTests`, `WorkshopWireTests`, `WorkshopPhysicsLaw*`, `RedundantRowFitTests`, `SubstepPassesTests`) on the rule-1 build: 1 failed, 999 passed, 0 skipped.
  - **All 7 F1 rows pass unedited.**
  - The one failure was the new `StaticSleepLanes` case. It addressed body 0, which is dynamic in the generic world, so the test now finds the static body.
- `IslandSleepTests` after the fix: 17 of 17 passed.
- Full round (run 6, solution build 0 warnings 0 errors, `dotnet test CuriousContraptions.slnx --no-build --no-restore`): 13 failed, 8520 passed, 0 skipped. The 13 are the binlog guards (`CSharpStaticGateTests` ×10, `GameFloatGuardTests` ×1, `WireSchemaGuards` ×2), which need `CSHARP_STATIC_GATE_BINLOGS`, the same as run 4. Raw: `.tools/engine-islands-sleep-evidence/run6.log`.
- Maintainability gate: PASS, 0 violations.

**D7 catalogue check: STOP.** The ruling: "D7's 2⁻¹³·g_ref threshold (about 1.2e-3 m/s²) must lie below the smallest sustained catalogue load divided by the heaviest body it can push … If D7's threshold is above what the catalogue needs, STOP and report the numbers."

*The threshold.* A sleeping body wakes when |F − F₀| > 2⁻¹³(|F₀| + m·g_ref). For a new load on a body at rest, that is an acceleration of:
- **2.4·10⁻³ m/s²** when it rests under gravity (|F₀| = m·g);
- **1.2·10⁻³ m/s²** only when its net L2S load is zero, for example a neutrally buoyant floater (`TennisBall` or `Balloon` buoyancy equal to g).

*The catalogue.*
- The only sustained continuous source acting on bodies is the Fan's airflow. No magnet, field or other jet element exists yet.
- The Fan's `force` parameter is a continuous `Real` on [0, 40] N, default 9 N (`elements/Fan/FanElementDeclaration.cs:22`).
- A receiver also takes only the fraction `weight × pressureScale × slip/flowSpeed` of the rated force (`CuriousContraptions.Abstractions/ConicalAirflow.cs:24`). `weight` is the cone coverage, in (0, 1].
- Airflow receivers and their masses:

| Receiver | Mass (kg) | Source |
|---|---|---|
| `TennisBall` | 1/1024–1024, default 0.35 | `elements/TennisBall/TennisBallElementDeclaration.cs:16` |
| `Balloon` | 0.125–8 | `elements/Balloon/BalloonElementDeclaration.cs:21` |
| `BowlingBall` | 4 | `elements/BowlingBall/BowlingBallElementDeclaration.cs:53` |
| Ball (basketball) | 1 | `elements/Ball/BallElementDeclaration.cs:50` |
| `Baseball` | 0.15 | `elements/Baseball/BaseballElementDeclaration.cs:21` |

The `Weight` (up to 8 kg) is not a receiver.

| Pair | Nominal F/m (full coverage) | Below D7? |
|---|---|---|
| Literal minimum: Fan force → 0 N, or a cone edge with coverage → 0 | → 0 | yes: no catalogue floor exists |
| Default 9 N on the heaviest receiver, a 1024 kg `TennisBall` resting | 8.8·10⁻³ | no at full coverage; yes for coverage < 0.27 or Fan force ≤ 2.4 N |
| The same ball neutrally buoyant | 8.8·10⁻³ | yes for Fan force ≤ 1.2 N |
| Default 0.35 kg `TennisBall`, neutrally buoyant | — | yes for Fan force < 0.42 mN, or default 9 N with coverage < 4.7·10⁻⁵ |
| Default 9 N on an 8 kg `Balloon` | 1.125 | no unless coverage < 0.002 |
| Default 9 N on the 4 kg `BowlingBall` | 2.25 | no unless coverage < 0.001 |

So D7's threshold lies above what the catalogue can author: no smallest sustained catalogue load exists. I did not write the row "a sleeping body woken by the weakest catalogue continuous source", because there is no such source to test. D7 is unchanged.

*Proposal for the ruling (not adopted).* What matters for gameplay is whether a load below D7 would move the sleeping body at all.
- **Resting receivers.** Friction and rolling resistance resist a push below μ_r·g. The material domain caps μ_r at 0.1, and the catalogue Ball uses 0.035, so μ_r·g ≈ 0.34 m/s², about 140× D7's 2.4·10⁻³. If the engine's rolling and friction rows hold a body still under a push below μ_r·g, a resting receiver cannot be moved by a load D7 misses. I have not verified that hold in this slice.
- **Floating receivers** (no resisting contact: a neutrally buoyant `TennisBall` or `Balloon`). The gameplay bound is the terminal speed a/c against the 0.01 m/s sleep speed.
  - `Balloon`: default drag 0.4/s gives a floor of 4·10⁻³ m/s². That clears D7's 1.2·10⁻³.
  - `TennisBall`: default drag 0.04/s gives a floor of 4·10⁻⁴ m/s², below D7. So a neutrally buoyant tennis ball asleep under a load between 4·10⁻⁴ and 1.2·10⁻³ m/s² stays asleep, though awake it would drift at more than 0.01 m/s. For a 0.35 kg ball that means 0.14–0.42 mN at full coverage.
  - With drag 0, which both domains allow, there is no floor.
- **Options:**
  - (a) Accept D7 and record the neutral-floater gap as a named limit.
  - (b) Lower D7's absolute part for bodies with no resisting contact.
  - (c) Bind the threshold to each body's declared drag, a/c.
  - (d) Wake every sleeping receiver when a Fan's delivered load on it first becomes nonzero. This is a typed `WakeRequest` from the airflow producer when a receiver's sampled weight goes from 0 to more than 0, so it is generic and the same for any source.

  Option (d) needs no threshold. It also matches how the other producers already wake their bodies.

The remaining rows (S2, S3c–e, S4 surface, capture and Declared control, S5's remainder, S7, S11, S12, S14, S15, S17, S18) wait on this ruling, per the STOP.

## E6 — producer airflow wakes and the remaining rows, pre-token (20 December 2026, implementer)

**Producer wake (`37c6325c`).** The coordinator's ruling on the D7 STOP (Spec Change Log entry 5) is built. The airflow step sums the impulse and moment it delivers to each dynamic body; a sleeping body records their magnitudes on its first asleep substep (lanes 184 and 188), and any later difference sends `WakeRequest(DeliveredLoad)`, with no threshold. Rows (1)–(4): a zero-g, drag-free floater woken by a 0.01 mN fan's onset; a second jet waking the jet-held ball, with the unchanged-jet control; the 0 N and float.Epsilon N boundary (nothing delivered, nothing woken). No run control sets a fan's force, so the "change of delivered force" row starts a second source through the source-enable run control.

**Rows written (one commit each through the hook, 153 passed, 0 skipped every time):**
- `18354526` S5: Directional first-tick commands (0.4 mm arrived, 0.75 mm not), re-send stays arrived, re-command 0.75 mm away is not, and the disturbance hysteresis (a 30 N pulse leaves it 0.6–0.9 mm off and arrived; 38 N takes it 1.2–1.8 mm off, it travels and returns). S5's Reset row: the drive reads `Pending` at admission and follows the Run-start rule on its first tick; the committed read of a Reset through the harness waits for D13's wire field.
- `00592bbc` S3d (a jet starting on a resting box), S3e (a belt starting under a sleeping box), S4 (a 0.01 rad/s belt keeps its box awake; a capture turning below the sleep spin keeps its rotor awake) and S4's control (a Declared row holds its island awake only with a damper, built through `RowSourceAssembly`).
- `e72e48b8` S2 (a rolled 2 kg ball at 4 m/s topples a sleeping three-box stack; the wide control misses and the stack stays asleep) and S12 (a 1 W flywheel's speed within 1 % of its lone run while a distant stack sleeps and holds still).
- `549d4dfd` S17 (a box follows a deflating gas body through sleep: gap ≤ 1 mm until the store is Empty, asleep at the end).
- `ac80beb6` S11 (a sleeping body's contact-load sensor repeats its last committed reading) and S14 (sensor occupancy survives sleep: one entry, no exit; the control outside the volume has no entry). `LawScene` gains a `ContactLoad` sensor builder.
- `bd1c5d3e` S15 (`IslandSleepLifecycleTests`, on the production harness): awake at Run start, asleep within the guard, unchanged through Pause and Resume, awake after Reset and asleep again, and a saved scene loaded into a new session starts awake and sleeps within the guard.
- `0b0008eb` S7 threshold rows (six cases, each at least 2.4× from its threshold).
- `f1c6b7a1` S13's retention-release and finite-work rows, each with an unreleased control.
- S3c: S8's struck box is the row (Spec Change Log entry 6).

**Readings and requests (Spec Change Log entry 6).**
- *S7, for acceptance.* No L2S load can change on a sleeping body without another wake firing first: airflow wakes through its producer; an ambient load changes only with its inventory fraction, which changes mass and wakes through `ShapeChange` (`Gas.cs`); gravity is constant; drag is zero at rest. So no Run reaches D7's threshold, and the rows drive `IslandSleep.Settle` on a `RowBodyTable` directly instead of through `LawScene`.
- *S18, cut requested.* No fracture of a static body exists. Integrity observers sit only on dynamic gas bodies and only open their outlet; no collider is removed. The rupture's `Removal` wake is covered by S17's gas body.
- *S2.* The ball that topples the stack follows the bottom box it knocks out, so "captured on its own side" is read as at rest within 0.3 m of the footprint and behind that bottom box (it ends about 0.2 m behind it; the top box drops 0.4 m).
- *S15.* Save is accepted only while building, so the scene is saved after the Run is Reset.

**Runs.**
- Solution build: 0 warnings, 0 errors.
- Full round (run 7, `dotnet test CuriousContraptions.slnx --no-build --no-restore`, `.tools/engine-islands-sleep-evidence/run7.log`): `CuriousContraptions.tests` 13 failed, 8557 passed, 0 skipped; `E2eRunner.Tests` 390, `BundleElements.Tests` 334, `Coverage.Tests` 135 and `WorkerAotGuard.Tests` 17 passed, 0 skipped. The 13 are the same binlog guards as run 6 (`CSharpStaticGateTests` ×10, `GameFloatGuardTests` ×1, `WireSchemaGuards` ×2), which need `CSHARP_STATIC_GATE_BINLOGS` from the full round's compiler logs, not a code change.
- Compiler-proof capture (the [local verification commands](../../../docs/delivery-workflow.md#local-test-authority): SDK 10.0.403, Node v26.12.1 checked, the five nonincremental logs, each solution and web build 0 warnings, 0 errors), then `CSharpStaticGateTests`, `GameFloatGuardTests` and `WireSchemaGuards` with those logs: 148 passed, 0 failed, 0 skipped. The 13 run-7 failures pass.
- Run 7's toolchain prefix named a Node directory that does not exist, so its Node harnesses ran on the system Node (v26.15.1), not the pinned v26.12.1. The merged-SHA full round runs with the pinned Node and the captured logs.
- Maintainability gate: PASS, 0 violations.
- S7's re-sleep: `ASecondJetStartingOnASleepingJetHeldBallWakesItAndAnUnchangedJetDoesNot` requires the woken ball to be asleep again at the end of the Run under its new two-jet load, so a stale reference recorded before the wake would fail it.

**Held for the merge:** the D13 sleep field on the `.fbs` body read and `PhysicsBodyRead`, `DriveArrival` on `PrismaticMotorRead`, the bindings regenerated from the merged schema, and the R1 performance measurement.

## E7 — the publish token: merge, contact-observation seams, D13, DriveArrival, S5 Reset row, R1 and the full round (20 December 2026, implementer)

**Merge (`1e1c83bb`).** `origin/main` at `20a1f40f` (ENGINE-CONTACT-OBSERVATIONS published as `f44227f9`) merged once through the hook. Conflicts were in `WorkshopPhysicsEngine.Gas.cs`, `WorkshopPhysicsEngine.RowCapture.cs` and `WorkshopPhysicsLawTests.cs`. Main's `CommitIntegrity` replaces this story's, and the rupture-time `WakeAround(Removal)` is dropped: a strike wakes the observer through its contact row, and outlet deflation wakes through `ShapeChange`. Both `CommitSleep` and main's `CaptureIntegratedVelocities` are kept, in that order. S11 and S17 take main's `ContactLoad` builder and `ContactIntegrityDeclaration` signature. Merge-affected classes: 1,453 passed, 0 failed, 0 skipped (`.tools/engine-islands-sleep-evidence/merge-affected.log`).

**Sleep × contact observations (`2cc2c39c`, `IslandSleepContactRowTests`, 4 cases).**
- `CaptureIntegratedVelocities` reads zero for a sleeping body by construction: L7 zeroes and skips asleep bodies.
- A touch held through sleep: one begin and no end from landing to the end of the Run, with the box asleep before a strike wakes it and asleep again at the end.
- A strike on a sleeping integrity observer: it publishes once, after the wake tick; the below-threshold case publishes nothing.
- A storeless contact work: at least one occurrence before sleep and none once the box is asleep.

**Candidate (`1e8a1c94`).**
- D13: `PhysicsBodyRead.Sleep` (validated, in `HasSameBits`), body wire lane 84 (padding 88..96), and `ReadDynamicBodies` fill it. The `.fbs` declares `enum BodySleepPhase` and `BodyRead.sleep: uint32`, because flatc refuses an enum struct field without a zero member (the `RunControlCommandRecord` precedent). C# and TS bindings regenerate in the build. The TS mock `mockBody` defaults to the generated `BodySleepPhase.Awake`, and `tools/e2e` type-checks clean.
- `DriveArrival` on `PrismaticMotorRead`, read from the arrival lane and carried by `ActuatorDriveRecord.motor_arrival`. `ReadPrismaticMotor` refuses an undriven prismatic, whose arrival lane holds no value; candidate validation reads the motor only for driven joints.
- Tests: body-wire round trip with undefined-phase refusal (0 and 3); the FlatBuffers physical read round trip carries an asleep body; the undriven-motor refusal. S5's Reset row runs through the harness on the Linear Pusher (`Pending` built → arrived → Reset `Pending` → `Travelling` on the first tick → arrived again).
- S15 and S5 now read the committed read (`WorkshopRead.Bodies[i].Sleep`, `ReadPrismaticMotor(...).Arrival`) instead of raw lanes.
- The test construction sites of `PhysicsBodyRead` (56) and one `PrismaticMotorRead` gain the new positional argument, with no default parameter.
- D13-affected classes before the commit: 1,589 passed, 0 failed, 0 skipped (`d13-affected.log`).

**R1 (AC6, non-gating).** Debug build, Apple M4 Max (16 cores), `RowKernelPerformanceFixtures.RestingGrid`, 240-tick settle then 600 measured ticks, 1 warm-up + 5 runs, median (min–max) per tick. The probes were throwaway tests, not committed (`r1-before.log`, `r1-after.log`). Before: main `20a1f40f`, which integrates every dynamic body. After: the candidate.

| Grid | Before tick ms | After tick ms | Bodies integrated per substep, before → after |
|------|------|------|------|
| 8 × 8 | 1.617 (1.614–1.641) | 1.236 (0.771–1.618) | 64 → 0.0 |
| 16 × 16 | 10.254 (10.158–10.382) | 6.921 (6.754–7.056) | 256 → 0.0 |
| 32 × 32 | 167.804 (162.037–183.286) | 154.697 (151.817–173.665) | 1,024 → 0.0 |

Every grid is asleep for the whole measured window. No regression. The 32 × 32 tick remains dominated by the work that still runs for sleeping pairs (broadphase and narrowphase contact generation); that is reported for the performance stories, not fixed here.

**Full round on `1e8a1c94`** (`.tools/engine-islands-sleep-evidence/full-round.sh`; env.log records HEAD and status before and after, Node v26.12.1, SDK 10.0.403). The five compiler logs were captured nonincrementally, and every solution and web build had 0 warnings and 0 errors.
- `CuriousContraptions.tests`: 8,700 passed.
- `E2eRunner.Tests`: 374 passed.
- `BundleElements.Tests`: 335 passed.
- `Coverage.Tests`: 135 passed.
- `WorkerAotGuard.Tests`: 17 passed.
- Total 9,561 passed, 0 failed, 0 skipped.
- Registration filter: 1,062 passed, 0 failed, 0 skipped.
- Maintainability gate: PASS, 0 violations.
- `git diff --check origin/main`: one whitespace-only line in this run log, which this records commit removes.

## E8 — review repair: D8's row rule, awake load tracking, deletions (20 December 2026, implementer)

Both reviews of `1e8a1c94` failed. The coordinator's rulings (20 December 2026, under owner delegation) are built in candidate `92492df9`; the contract records them as Spec Change Log entry 9 and Physics Core §5.3 as the [row rule](../../../docs/design/physics-core-and-soa.md#row-rule).

**D8 path: the row rule, not the fallback.** Feasibility: the engine already carries per-substep state through `KeepCarriedState`/`DiscardCarriedState` (the warm store), so a record of the previous substep's rows survives a discarded candidate with no new mechanism. `SleepRowWatch` runs after `_ledgerProvision.Assign` and before `_rowBudgets.Resolve`, compares non-contact rows by warm key on values that never follow motion, and names every body of an added, removed or changed row (awake bodies restart their count). A new engine compares its first substep against an empty record (the same rule: every row reads as added); that keeps `PaidWindingRetainsAndIndependentReleaseReturnsToRest` (a second engine advancing a committed world) passing unchanged, at the cost of one wake and re-sleep. In production the transport builds its engine only at admission (`BrowserGpuTransport.cs` lines 51 and 111) and keeps it through Pause and Resume until the Run ends (line 150), so every body it first compares is awake and the empty record changes nothing.

| Finding | Repair | Test (Run through the engine) |
|---|---|---|
| Blind F1 (High): a clutch opening drops its ratio row and wakes nothing | Row rule | `AClutchOpeningUnderASleepingDrumWakesItAndItSwingsDown`: opening wakes the drum on the opening tick and it swings > 1 cm in 0.5 s; control (clutch closed) never wakes, position unchanged |
| Blind F2 (Medium): prismatic wake lost on a discarded retry | Row rule; record kept and rolled back with the warm store; the `ServoCommands.Begin` wake deleted | `ADriveSupplyClosingOnASleepingSliderWakesItTheSameWithOrWithoutADiscardedAttempt`: both Runs travel > 0.05 m and end within 0.5 mm of each other |
| Informed 3 (Medium): load onset at the transition or reference substep absorbed | Awake bodies compare each substep's L2S load (threshold 2⁻¹³) and delivery count with the previous substep's; the reference is the last awake substep's load; asleep, a count change wakes and the first asleep substep records the delivered magnitudes | `ALoadStartingAsABodyFallsAsleepOrOnItsFirstSubstepAsleepMovesIt` (onset at each substep, 0.01 N above and 0.03 mN below the threshold; control alignment read at L4 and stays asleep) |
| Informed 1 (High, forward-only) | `CarryLateWakes` and its call deleted; E3's line corrected | — |
| Informed 2 / blind F3 (Low) | `WakeCause` = {`ShapeChange`}; `DriveCommand`, `Removal`, `FiniteWork`, `Edit`, `DeliveredLoad` deleted | — |
| Informed 4 (Low) | deferred-work "Resting stack settling" entry deleted (absorbed here) | — |
| Informed 5 (Low) | `.fbs` declares `DriveArrival` and `PrismaticDrivePhase`; lanes stay `ubyte`; bindings regenerated by the build | `CSharpRefusesAnUndefinedPrismaticMotorPhaseOrArrival` (arrival 0 and 4, phase 6 refused; control decodes) |

**Producers deleted** (subsumed by the row rule): revolute supply-change and target-change detection (`_changedRevoluteDrives`, `RequestTickWakes`); cut-span wakes (`_cutBodySlots`); the prismatic `ServoCommands.Begin` wake; the retention release wake (`SimPrismaticRetention.Request`); the airflow `WakeOnDeliveredLoad` request (now `MeasureDeliveredLoads`, read by L5). **Producer kept:** `ShapeChange` from the gas mass and shape edits, because a mass or radius change is no row value and contact rows are not compared.

**No request after the mark** (why `CarryLateWakes` was dead): `PrepareTickSupply` and the physical requests run before the substeps; the gas edits add `ShapeChange` in `AdvanceGas` before each row substep's mark; every other cause is a row change read at L4 of the same substep.

**Body record 192 → 208 bytes:** `BodySleepDeliveriesOffset` 192 (u32), `BodySleepDeliveredImpulseOffset` 196, `BodySleepDeliveredMomentOffset` 200 (f32), padding 204 (zero; validated). The Mid lanes are midpoint-only. `DynamicSleepLanesRefuseValuesL5CannotWrite` gains the negative delivered impulse and nonzero padding cases; its delivered-record control writes the new lanes.

**Existing tests changed (AC3):** `LoadChangesBeyondTheThresholdWakeAndSmallerOnesDoNot` sets its recorded load to the held load (the reference is now the last awake substep's load, not the first asleep one's); comment wording in `IslandSleepTests` and `PositionDriveArrivalTests` (delivery comparison, not producer); `LawScene.Clutch` returns the transmission identity for its consumer node. S3a and S3b are kept and now exercise the row rule.

**Residual gaps as first reported** (all resolved by the coordinator's rulings in E9: the first fixed, the second unreachable, the third threshold behaviour): a store emptying under a sleeping drive (budget resolution is not compared); a kinematic anchor moving under a sleeping jointed body; an already-delivering source whose size changes by less than the load threshold exactly on the transition substep or the first asleep, with no count change.

**Affected checks before the commit:** sleep, arrival, pusher, retention, clutch, transmission, wire, airflow, gas, rope and related classes: 1,756 passed, 10 failed, 0 skipped (`affected2.log`); every failure a `CSharpStaticGateTests` refusal for the missing `CSHARP_STATIC_GATE_BINLOGS`, an environment precondition, and all of them pass in the full round below; the pre-commit hook's static gate passed 153/0/0 with captured logs.

**Full round on `5d2f8003`** (candidate `92492df9` plus its records; `.tools/engine-islands-sleep-evidence/full-round.sh`; env.log shows HEAD `5d2f8003` and a clean tree before and after, Node v26.12.1, SDK 10.0.403; the five compiler logs captured for the static gate). origin/main was still `20a1f40f`.
- `CuriousContraptions.tests`: 8,713 passed.
- `E2eRunner.Tests`: 374 passed.
- `BundleElements.Tests`: 335 passed.
- `Coverage.Tests`: 135 passed.
- `WorkerAotGuard.Tests`: 17 passed.
- Total 9,574 passed, 0 failed, 0 skipped: the first candidate's 9,561 plus 13 new cases (7 in `IslandSleepWakeRuleTests`, 2 sleep-lane cases, 4 motor-lane cases).
- Registration filter: 1,062 passed, 0 failed, 0 skipped.
- Maintainability gate (run separately): PASS, 0 violations.
- `git diff --check origin/main`: clean.

## E9 — the coordinator's rulings on E8's open items: payable state, S16, reachability (20 December 2026, implementer)

The row rule is accepted (rulings of 20 December 2026, under owner delegation; contract Spec Change Log entry 10). Candidate `c3115359`.

| Item | Ruling | Done |
|---|---|---|
| `RowFamily` in `SleepRowWatch` | (b) amend D14 | D14 amended; `SleepSourcesReadNoRowFamilyOrElement` now lists `SleepRowWatch.cs` with its one allowance, `RowFamily.ContactNormal`, `.FrictionPatch` and `.RollingRow` once each; any other family fails it |
| R1 | accepted, non-gating | Not re-measured: the repair adds O(rows) per substep (one comparison per non-contact row, one record copy per committed tick), and RestingGrid is contact-only |
| Gap (a): a store emptying under a sleeping drive | fix in this slice, inside the row rule | `RowValues` gains `Payable`: how many of the row's payers (its store payer and each consumer's) pass `LedgerPayers.Delivers` on the amount the committed state opened them with at the substep's start. `Compare` takes the substep's `LedgerPayers`. One rule, no producer |
| Gap (b): a kinematic anchor | check reachability | Unreachable: `RigidMotionKind` and `KinematicMode` are {Static, Dynamic}; candidate validation refuses any change to a static body (`PhysicsGpuAbi.cs`, "Static body changed."); joint frames are declarations. The only moving bodies are dynamic and join a jointed sleeper's island through the joint row. Deleted from the residual list |
| Gap (c): sub-threshold airflow size change | accepted as threshold behaviour | D7 reworded: below 2⁻¹³·(|F₀| + m·g_ref) is by definition no load change |
| Probe slip | recorded, non-blocking | — |

**Tests.**
- `ASleepingHoldingDriveWhoseSharedSourceAnAwakeConsumerDrainsWakesAndItsLoadFalls` (Run): a held arm and a spinning wheel share one source. At 0.05 J the awake wheel drains it after the arm falls asleep; the arm then wakes and moves more than 5 cm. Control: a 1000 J source, and the arm stays asleep and unmoved. On today's engine an emptied electrical source also closes no route, which removes its drive's row, so this Run passes through either change.
- `ARowWhoseStoreStopsPassingThePayableTestNamesItsBodies` (the watch's defined interface) isolates the new value: a store-paid row source with unchanged row values names its body when its store falls to 0 J, below its minimum payable work. Control: 0.5 J, still payable, names nothing.

**Affected checks before the commit:** sleep, wake rule, arrival, pusher, retention, clutch, transmission, wire, airflow, gas, rope, supply, ledger, battery and the S16 guard: 1,951 passed, 0 failed, 0 skipped (`affected3.log`). The pre-commit hook's static gate passed 154/0/0 with captured logs.

**Full round on `fb4c9ca7`** (candidate `c3115359` plus its records; env.log shows HEAD `fb4c9ca7` and a clean tree before and after, Node v26.12.1, SDK 10.0.403; the five compiler logs captured). origin/main was still `20a1f40f`.
- First run: 9,578 passed, 1 failed, 0 skipped. The failure was `ShapeRouteTests.TheShapePairDispatchAllocatesNothing`: it expected 0 allocated bytes and read 24,624 on the test thread across 49,000 `ShapeRoutes.Pair` lookups. That code and test are unchanged since main and this story does not touch them. The test passed in the round on `5d2f8003`, and 3 of 3 isolated reruns pass. It is a pre-existing flake reported to the coordinator, not changed here. Its logs are in `repair/round2-flake/`. (Diagnosis corrected in E10: the test already measures `GC.GetAllocatedBytesForCurrentThread()`, so the bytes come from the test thread itself and the cause is unknown; it is not load-dependent.)
- Rerun, unchanged tree and HEAD: `CuriousContraptions.tests` 8,718, `E2eRunner.Tests` 374, `BundleElements.Tests` 335, `Coverage.Tests` 135, `WorkerAotGuard.Tests` 17. Total 9,579 passed, 0 failed, 0 skipped: 9,574 plus 5 new cases (2 Run, 2 interface, 1 S16 file case).
- Registration filter: 1,063 passed, 0 failed, 0 skipped.
- Maintainability gate (run separately): PASS, 0 violations.
- `git diff --check origin/main`: clean.

## E10 — round-2 re-review repair: discard test, flake owner, seam 2 (20 December 2026, implementer)

The blind reviewer passed `fb4c9ca7`; the informed reviewer failed it on one Medium and two Lows (contract Spec Change Log entry 11). Candidate `7e57495d`.

| Finding | Fix |
|---|---|
| Medium: `ADriveSupplyClosingOnASleepingSliderWakesItTheSameWithOrWithoutADiscardedAttempt` cannot fail if `SleepRowWatch.Discard()` does nothing, because the slewed drive row is held and keeps the island awake | Replaced by `AClutchOpeningUnderASleepingDrumWakesItTheSameWithOrWithoutADiscardedAttempt` on the clutch scene (now built by one `ClutchedDrum()` helper shared with the clutch test). The retried Run advances the opening tick into a scratch candidate, calls `DiscardCarriedState`, then advances it again. Through `RowAssembled` both Runs read the opening tick's tables (precondition: rows read > 0) and find no row with `HoldsAwake` (the rotor drive's target is 0 rad/s and the ratio row has left: an opening clutch is not engaged from its first tick), so the retried drum can wake only through the watch's rollback. Both Runs are asleep before the tick, first awake on it, swing more than 1 cm in 0.5 s, and end within 1 cm of each other. Defect excluded: a broken Discard leaves the discarded attempt's rows recorded, so the retry sees no change and the drum stays frozen (nothing else changes on the island after that tick, so it never wakes) |
| Low: the ShapeRoute allocation flake had no owner and a wrong diagnosis | Recorded in TODO and `deferred-work.md`: owner ENGINE-SENSOR-VOLUMES, assigned 20 December 2026 by the coordinator, fix before its full round; justification: pre-existing, no link to this diff (neither the test nor `ShapeRoutes` changed), the clean rerun on the same HEAD meets full-round authority. Diagnosis corrected here and in E9: the 24,624 bytes are the test thread's own, cause unknown; JIT tiering or on-stack replacement, or lazy initialisation, are candidates |
| Low: seam 2's "nothing else changes sleep state" was inaccurate | `docs/design/architecture-and-isolation.md` seam 2: a `DrivenSurface` start wakes through [Physics Core §5.3's keep-awake rule](../../../docs/design/physics-core-and-soa.md#sleep-rule) (a held contact-family row wakes a sleeping island that holds it); the load and airflow comparisons change sleep state; the closing sentence names the row rule, the keep-awake rule, the load and airflow comparisons and the typed requests as the only ones |

**Future-work notes (epics.md).** ENGINE-TENSILE-EXTENSIONS: a taut span's row includes every dynamic guide body (Constraints §4), but `CouplingRowAssembly.Span` opens it on A and B only, so a moving dynamic guide would not wake a sleeping rope end; unreachable while the Pulley is Static; that story keys span rows on their guide bodies. ENGINE-LARGE-ISLAND: a span at its reach threshold may flip in and out of the table and keep its island from sleeping; a sleep-efficiency concern, not a freeze.

**Affected checks before the commit:** the E9 filter plus `Docs`: 1,951 passed, 0 failed, 0 skipped (`affected4.log`; one test replaced by one). The pre-commit hook's static gate passed 154/0/0.

**Full round on `8f8fd893`** (candidate `7e57495d` plus its records; env.log shows HEAD `8f8fd893` and a clean tree before and after, Node v26.12.1, SDK 10.0.403; the five compiler logs captured, 0 warnings, 0 errors). origin/main was still `20a1f40f`.
- `CuriousContraptions.tests` 8,718, `E2eRunner.Tests` 374, `BundleElements.Tests` 335, `Coverage.Tests` 135, `WorkerAotGuard.Tests` 17. Total 9,579 passed, 0 failed, 0 skipped, first run (one test replaced by one, so the count is E9's).
- Registration filter: 1,063 passed, 0 failed, 0 skipped.
- Maintainability gate (run separately): PASS, 0 violations.
- `git diff --check origin/main`: clean.

## E11 — publication receipt (20 December 2026 UTC, 21 December local; implementer)

- Approved SHA: `f28772b11b18ed3f79a3d8f762ddab9ecfcb0b6f`. SnapshotApproval by the informed reviewer `a3412fd0bd8bd93d9`; the blind reviewer `aeface9f787a67d0d` also passed it.
- `git ls-remote origin main` before the push: `20a1f40fb05fc2c25d97d4d66d19db58695233d3`.
- `git merge-base --is-ancestor 20a1f40fb05fc2c25d97d4d66d19db58695233d3 f28772b11b18ed3f79a3d8f762ddab9ecfcb0b6f`: exit 0.
- `git push origin f28772b11b18ed3f79a3d8f762ddab9ecfcb0b6f:refs/heads/main` through the normal hooks (no force, no `--no-verify`): `20a1f40f..f28772b1`, exit 0, at 2026-12-20T16:24:04Z.
- `git ls-remote origin main` after the push: `f28772b11b18ed3f79a3d8f762ddab9ecfcb0b6f`.
- Remote production build, Pages artifact and deployment: unverified (owner instruction, 29 October 2026).
- Browser qualification: pending until the post-catalogue E2E phase.
- Status: done. The publish token passes to `engine-sensor-volumes`.

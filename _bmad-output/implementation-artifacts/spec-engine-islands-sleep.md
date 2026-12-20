---
title: 'Islands sleep by the one rule and wake only on a typed request (ENGINE-ISLANDS-SLEEP)'
type: 'feature'
created: '2026-12-20'
status: 'in-progress'
baseline_revision: '312d9ad93b9148e54a8e33b7a9cff939d1493c25'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/constraints-drives-and-transmissions.md'
warnings: []
deferred: []
---

<a id="islands-sleep-first-planning-step"></a>
## Planning record

- **Planned 20 December 2026** by the planner, launched by the coordinator in worktree `lane-tqc-b` on branch `engine-islands-sleep`, at origin/main `312d9ad9` (the ENGINE-SPATIAL-QUERIES receipt). Planning only; no source was edited.
- **Source:** [epics.md, Story ENGINE-ISLANDS-SLEEP](../planning-artifacts/epics.md) (Contract, Acceptance, Deletes, Unblocks); [engine stories index](../../docs/planning/elements/readiness/engine-stories-index.md) row 5 (dependencies 2 and 1a, both on main); owned row "waking sleepers on region entry" (EL-089); absorbed `engine-resting-stack-settling` (deferred-work entry from `spec-engine-restitution.md` D10).
- **Design authority:** Physics Core §4 step 4, §5.3 [sleep rule](../../docs/design/physics-core-and-soa.md#sleep-rule), §5.5 and §7; the layer model's seam contract 2 (`WakeRequest`) and Reset in [architecture §2.2](../../docs/design/architecture-and-isolation.md#engine-layer-model); position-drive arrival in [Constraints §2](../../docs/design/constraints-drives-and-transmissions.md#declaration-data).
- **Preflight:** `VerifyPolicy --bmad-check --route Auto` on `312d9ad9`: structural findings 0; semantic layers for the engine tier (blind hunter, edge-case hunter, intent alignment). Review tier: **engine**.
- **Planning Scoped Pass:** the coordinator's, 20 December 2026, under owner delegation (rulings in the Spec Change Log, entry 3). Sprint key `engine-islands-sleep` is `in-progress`. Implementation starts on `312d9ad9` and merges main once, at the publish token, after ENGINE-CONTACT-OBSERVATIONS and ENGINE-SENSOR-VOLUMES publish.
- **Coordinator numbering:** the coordinator's "orders 2 and 3" are ENGINE-CONTACT-OBSERVATIONS and ENGINE-SENSOR-VOLUMES (index orders 3 and 4). Neither is a dependency of this story; both share files with it (Concurrency).

<intent-contract>

## Intent

**Problem:** Every dynamic body is solved and integrated every substep for the whole Run. A settled stack, a resting ball or a parked carriage keeps costing kernel time, and the soft contact rows keep some three-box stacks in a slow 0.01–0.04 mm-per-tick limit cycle for over 10 s (deferred-work, restitution D10). No island, sleep state, timer or wake path exists (`IslandPartition` groups only bodies with rows, and only for the substep's solve). A prismatic position servo drives at |d|/h even at its target and has no arrival state, so a parked drive never reads still.

**Approach:** L5 gains the one sleep rule. Each substep it counts quiet substeps per body, applies the typed `WakeRequest`s, runs the DSU over every row, and puts a component to sleep when every body has been quiet for 0.5 s and no row holds it awake. L4 marks those rows from row data alone. A sleeping island keeps its rows and its last committed impulses but skips Push, Relax, PostBounce, Kick and integration, so its pose and velocity do not change and its observers read its last committed loads. Every seam-2 cause writes a `WakeRequest` addressed to body handles; nothing else changes sleep state. The prismatic position drive gains arrival with hysteresis per Constraints §2. Sleep state lives in the world body record and is on the committed read.

## Boundaries & Constraints

**Always:**
- One sleep rule (Physics Core §5.3): thresholds |v| < 0.01 m/s and |ω| < 0.02 rad/s for 0.5 s (240 substeps at 480 Hz), read as cited literals in tests; the rule is applied by L5 only. L5 reads the Row table's body entries and its `HoldsAwake` column, the `WakeRequest` queue and the bodies' velocities; it never reads a row family, a row's meaning, a joint, an element or contact depth.
- Sleep state changes only in L5: a component falls asleep by the rule, and wakes only through a `WakeRequest` or a row joining it to an awake body. Waking restarts the 0.5 s count for every body of the woken component.
- A sleeping body's committed pose and velocity are unchanged tick to tick. A sleeping island's rows commit their last impulses each substep, so every L8 observer (contact loads, touch rows, integrity, residence, pressure sensors) reads its last committed loads.
- Thermal links, residence and aperture sensors, triggers, timers and stores stay active for sleeping bodies; sleep removes only the mechanical solve and integration.
- Reset re-admits into a fresh engine, so every body starts awake with a zero count and every drive's arrival is pending. Candidate Discard rolls sleep state back with the world bytes. Pause and Resume leave it unchanged.
- Closed sets are enums end to end (`BodySleepPhase`, `WakeCause`, `DriveArrival`); records grow only at their tail padding or by a declared stride change; the one wire schema generates the C# and TypeScript bindings.
- Puzzle outcomes and causal order are unchanged for every lesson and catalogue test: a sleeping body that should move is woken before it would have moved.

**Never:**
- A sleep-off setting, flag or test mode (coordinator decision 41); a second integration loop, a second partition, or a per-element sleep or wake rule.
- Waking by polling, by contact depth, by a row family name, or by an element's identity; a wake from a run control or edit that changes no committed value.
- Rest-velocity snapping of an awake body; any velocity change of an awake body by this story.
- Hash, byte-identity or golden-trace acceptance; skipped, explicit or filtered tests; mutants; browser runs.
- Out of scope, with owners: the revolute position drive and its Continuous wrap (ENGINE-JOINT-KINDS, order 14; ruling R1); `ExternalImpulse` producers (ENGINE-IGNITION-BLAST blast half, order 28; ruling R2); force regions and region entry (ENGINE-FIELD-FORCE, order 26; ruling R3); the one `ShapeDelta`/`MassDelta` channel (ENGINE-STATE-DELTAS: this story wakes at the existing in-place gas edits and the channel inherits the wake); counting fracture holds (their story sets `HoldsAwake` on its rows); manifold caching or L3 skipping of sleeping pairs (a performance follow-up only if the R1 fixture's record under AC6 shows the need); island-parallel solving (ENGINE-SOA-SIMD).

## I/O & Edge-Case Matrix

Every row runs the production engine through `LawScene` or the integration harness. Sleep is read from the committed body read (`BodySleepPhase`, D13). "Within the threshold plus guard" means the first asleep tick is ≤ 0.5 s after the body last moved above a threshold, with a stall guard of 10 s as the test's deadline; the timing assertion is the guard, not an exact tick. Oracles are cited literals (the epics' values or the §5.3 thresholds), never production constants. Each row's failure note follows defect → predicted → correct, with the tolerance under half the gap.

| Row | Input / State | Expected Output / Behavior | Control / Boundary |
|-----|--------------|---------------------------|----------------|
| S1 | Three-box stacks (the restitution test's gaps {0.5, 1, 2} mm × middle offsets {0, 10} mm × e ∈ {0, 0.3, 0.6}) dropped onto the bench | Every box asleep by 10 s; while asleep each box's committed position, rotation and velocity are identical tick to tick (the "do not change" contract, a defined-interface invariant); no box falls. The existing ENGINE-RESTITUTION assertion is kept: after 1 s every point moves slower than the 0.1 m/s bounce threshold | Defect: the soft-contact limit cycle keeps resetting the count → never asleep at 10 s. Control: a box dropped alone sleeps too |
| S2 | A settled asleep stack of three boxes; a ball rolled into the bottom box | The stack reads awake no later than the tick the ball's contact with the bottom box begins. Stated outcomes (epics: capture, toppling, event order; no recording): the ball is captured, ending at rest within 0.3 m of the stack's footprint on its own side (the receiving clearance; a pass-through or rebound ends beyond it); the top box topples away from the ball (its centre ends more than one box height below its start, on the far side of the stack's centre line); the ball–bottom-box contact begins before the top box touches the bench | Control: the same ball rolled 0.5 m wide of the stack → the stack stays asleep for the whole Run and its poses do not change. Defect: a sleeping box treated as fixed → the ball stops dead and the stack stands |
| S3 | Wake causes, each on an asleep island: (a) a revolute velocity drive's run-control target 0 → 1 rad/s; (b) its supply opened (source enable off → on); (c) a struck body (ruling R2's substitute for `ExternalImpulse`); (d) an airflow jet enabled onto a resting box (ruling R3's substitute for a field region activating); (e) a `DrivenSurface` source starting under a resting box | Each wakes on the next committed tick and its driven or pushed body moves | Control (epics): a velocity drive at 0 rad/s re-sent 0 rad/s every tick on a steady supply stays asleep for 2 s. The epics' "0 m/s" names a linear velocity drive; none has a runtime target, so the revolute velocity drive's 0 rad/s is the same case on the one run-controlled drive (explicit mapping). Defect: wake on every command → awake at 2 s |
| S4 | Keep-awake rows: a velocity drive at 0.01 rad/s (below 0.02); a `DrivenSurface` at 0.005 m/s with a box on it; a rotary capture whose Ω is below 0.02 rad/s | Each island stays awake for 10 s and its driven body keeps moving | Control: a `Declared` row with c = 0 and v_T ≠ 0 (test interface `RowSourceOverride`; no delivered source declares it) sleeps within the threshold plus guard |
| S5 | Prismatic position drive (bound 0.5 mm, Constraints §2), Fixed target commanded 0.1 m away | Travels, arrives (`DriveArrival.Arrived` on the committed drive read) and the island sleeps; a disturbance leaving it 0.75 mm off keeps it arrived (it stays asleep after waking); one leaving it 1.5 mm off takes it out (it travels back) | Run start 0.4 mm off: arrived on the first tick; 0.75 mm off: not arrived. Directional first-tick commands to targets 0.75 mm and 0.4 mm away: not arrived / arrived. A re-command to a target 0.75 mm away: not arrived. The same target re-sent every tick: stays arrived. Reset: arrival pending again, then the Run-start rule |
| S6 | Continuous revolute position drive at −3.0 rad commanded to +3.0 rad | Turns the short way, 0.283 rad | Re-pointed by ruling R1 to ENGINE-JOINT-KINDS' acceptance (with its typed `WakeRequest` on a new command); no test here |
| S7 | 0.1 kg r = 0.1 m sphere asleep against a static ceiling, held by a 2 N upward jet (net L2S load 1.019 N, threshold 0.244 mN); a second jet enabled by run control | A 0.1 mN extra load: stays asleep 2 s. 4.9 mN: wakes; reads awake at 0.4 s and asleep again within the threshold plus guard | Torque couple (two offset jets; threshold 0.012 mN·m): 0.005 mN·m stays asleep, 0.49 mN·m wakes. Zero gravity (body gravity 0, threshold 0.120 mN): 0.05 mN stays asleep, 4.9 mN wakes (ruling R3: jet in place of a field load) |
| S8 | A sleeping 1 kg 0.2 m box on a μ = 0 floor; a 1 kg r = 0.1 m sphere at 2 m/s, e = 0.5 | The box reads awake no later than the tick contact begins; summed momentum 2 kg·m/s holds within 1% from the tick before contact to 0.1 s after | Defect: box woken after contact closes → the sphere rebounds off a fixed box (−1 kg·m/s) |
| S9 | A 0.2 m box sliding at 0.012 m/s (μ = 0) on a resting 1.0 m box | Stays awake 10 s; the top box travels 0.12 m ± 10% | 0.008 m/s: both boxes asleep within the threshold plus guard, and the top box's position does not change while asleep |
| S10 | A 2,048 kg box on a 1 kg box (mass ratio above R_adm = 1024) on the bench | Sleeps within the threshold plus guard though its contacts are deeper than δ_rest | Control: a 2 kg box on a 1 kg box sleeps too |
| S11 | A delivered contact load sensor under a box that falls asleep | While asleep the sensor's committed load reading is the same every tick, equal to its last awake reading | Boundary: on waking (S3a style) the reading changes again |
| S12 | A motor at its power limit driving a flywheel in island A; an asleep three-box stack 2 m away in island B | B stays asleep with identical poses for 5 s; A's motor reading is unchanged by B being present (its speed within 1% of a run without B) | Control: B alone stays asleep |
| S13 | Remaining seam-2 causes: a weight asleep hanging on a tensile span; the span cut | The weight wakes on the cut tick and falls | A held slider asleep, its retention released by physical request → wakes and moves; a finite-work request admitted onto an asleep body → wakes |
| S14 | Persistent link tables (epics: thermal links, sensor occupancy): a box comes to rest and sleeps inside a delivered residence sensor's volume | The sensor stays occupied by it for 5 s asleep, with no exit and no second entry, and through a wake that leaves it inside | Control: a box resting outside the volume never occupies it. Thermal links do not exist yet (ENGINE-THERMAL); L5 touches no link table, so they inherit this |
| S17 | Shape and mass change on a sleeping island: a box resting on a slowly deflating gas body (outlet open) | The box follows the shrinking top: its gap to the gas body stays ≤ 1 mm for the whole deflation, though the island may sleep between radius changes | Defect: no `ShapeOrMassDelta` wake → the box hangs in the air above the shrunken body (gap grows to the radius change) |
| S18 | Topology change: a box asleep on a breakable static shelf; a ball breaks the shelf | The box wakes on the break tick and falls more than 10 mm within 0.5 s | Defect: no `Topology` wake → the box floats where the shelf was (static bodies are unmerged, so no row wakes it) |
| S15 | Reset and Save/Load | After Reset every body reads awake and S1's stack falls asleep again within the threshold plus guard; a scene saved after a Run and loaded again starts all awake and falls asleep within the same bound | Pause then Resume while asleep: still asleep, pose unchanged |
| S16 | Architecture guard (named): sleep sources | The L5 sleep and partition sources reference no `RowFamily` member, no element namespace and no sleep-off symbol | — |

</intent-contract>

## Code Map

Baseline `312d9ad9`. Review tier **engine**. One slice in three task groups that each build and pass; pre-authorised split if review finds it too large: G1 + G2 | G3.

- `CuriousContraptions.Simulation/Rows/IslandSleep.cs` (new) -- L5's sleep state machine: per-body quiet counts from substep-start velocities, the `WakeRequest` queue (`WakeCause` enum: RowJoin, DriveCommand, Supply, PhysicalRequest, ExternalImpulse, RowSourceStart, LoadChange, ShapeOrMassDelta, Topology, Cut, RunControl), the load-change comparison (D7), the awake-body list L7 integrates (D5).
- `CuriousContraptions.Simulation/Rows/IslandPartition.cs` -- the DSU runs over every row; each component carries its sleep phase (D3); `Partition` returns awake islands for the passes and sleeping components for the commit of their retained impulses (D4). Islands without rows stay out of the solve as today.
- `CuriousContraptions.Simulation/Rows/RowTable.cs` -- one `HoldsAwake` bool column written by L4 (D2). `Rows/JointRowAssembly.cs`, `Rows/ContactRowAssembly.cs`, `Rows/CouplingRowAssembly.cs`, `Rows/RowSourceIntake.cs`, `Rows/RowAssembler.cs` -- each row writer sets it from the row's softness, bound kind, damping and Relax target (D2).
- `CuriousContraptions.Simulation/Rows/SubstepPasses.cs` -- Push, Relax, PostBounce and Kick iterate awake islands only; sleeping rows commit their retained impulses and warm state unchanged (D4). `Rows/RowWarmStore.cs` -- every keyed row keeps its committed λ (DOC: L5 writes warm{λ, rowState}).
- `CuriousContraptions.Simulation/Rows/ServoCommands.cs` -- arrival with hysteresis replaces the memoryless `atTarget` (D9). `SimConstraintSources.cs` (`SimJoint`) -- arrival and last-target fields. `WorkshopCollisionKernels.cs` (`SimBody`) -- sleep phase, quiet count, reference load.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs` -- `ReadBodies` and the body write-back carry the sleep lanes; `IntegrateBodies` loops over L5's awake-body list (D5); `ReadPrismatics` and the prismatic write-back carry the arrival lanes; `ApplyCuts` writes Cut requests. `WorkshopPhysicsEngine.RowCapture.cs` -- `AdvanceRowSubstep` calls L5 after L2S and measures sleeping bodies' loads there (D7); `WriteRowVelocities` leaves sleeping bodies at zero.
- `WorkshopPhysicsEngine.Supply.cs` (drive target and supply changes compared before the overwrite), `.Requests.cs` (physical requests), `.FiniteWork.cs` (admission), `.Gas.cs` (`RefreshInventoryMasses`, `RefreshGasShapes`: the changed body and bodies whose colliders overlap the changed collider), the `DrivenSurface` start (its source's speed leaving 0), and the integrity break in `CommitIntegrity` -- each writes its `WakeRequest` (D8).
- `engine/gpu/PhysicsGpuAbi.cs`, `.Header.cs` -- `BodyBytes` 160 → 192: `BodySleepPhaseOffset` 152 (u32), `BodyQuietSubstepsOffset` 156 (u32), `BodySleepForceOffset` 160 (3 × f32), `BodySleepTorqueOffset` 172 (3 × f32), padding 184..192; `Admission()` writes Awake and 0 (D1). `PhysicsGpuAbi.Constraints.cs` -- prismatic `PrismaticArrivalOffset` 204 (u32 `DriveArrival`), `PrismaticArrivalTargetOffset` 208 (f32), padding 212..224 (D9). `PhysicsWorldLayout.cs` -- the body stride.
- `CuriousContraptions.Abstractions/PhysicsBodyReadSet.cs`, `engine/gpu/PhysicsBodyWire.cs` (padding 84..96 gives the phase lane), `schemas/workshop_wire.fbs` (`BodyRead` gains `sleep: BodySleepPhase`) with its regenerated C# and TypeScript bindings and `tools/e2e/workshop-wire.ts` (D13). The prismatic read gains `DriveArrival`.
- `CuriousContraptions.Abstractions/PhysicalTolerance.cs` -- `ActuatorStopSlopMetres`' summary names the Joint Rest Error bound it also is (D9); no new constant.
- Tests: `CuriousContraptions.tests/IslandSleepTests.cs` (new: S2–S4, S7–S15, S17, S18), `PositionDriveArrivalTests.cs` (new: S5); `WorkshopPhysicsLawRestitutionTests.StacksStopBouncingAndStayWithinTheRestingEnvelope` rewritten as S1 (D15), keeping its 0.1 m/s point-speed assertion (ENGINE-RESTITUTION's acceptance) and replacing only the 0.05 mm late-motion envelope; `CSharpStaticGateTests` gains S16; `WireConformanceTests` and the wire schema tests for the new field; `RowKernelPerformanceFixtures` records R1's bodies integrated per substep (AC6).
- Docs and records: `deferred-work.md` (stack-settling entry resolved by S1); the engine-stories index row 5; `epics.md` status line; `TODO.md`; `sprint-status.yaml`; Physics Core §5.3 and architecture §2.2 only as the coordinator rules on R4 and R5.

**Deletes:** the memoryless `atTarget` expression and its three readers in `ServoCommands.Begin` and `Phase` (one arrival rule replaces it); the all-bodies loop of `IntegrateBodies` (replaced, not duplicated, by the awake list); the restitution stack test's "late per-tick motion ≤ 0.05 mm" envelope and its deferral note; the deferred-work stack-settling entry. Nothing else beyond ENGINE-ROW-KERNEL's (epics).

**Affected checks (re-run, not rewritten unless they assert awake motion):** every `RowKernelRestRunTests` creep test, `StackedContactSolveTests`, `DeclaredPrismaticDriveTests`, `LinearPusherTests`, `WoundSpringContractTests`, `SimPrismaticRetention` users, `FiniteWorkActuatorRowTests`, `RotaryCaptureRowTests`, the conveyor, clutch and motor tests, and the catalogue integration suite.

### Capability probe

Summary (detail in the run log): present and tested through Runs: the island DSU (`IslandPartition`, every lesson), revolute velocity drives with run-control target (`RunControlLane.RevoluteDriveTarget`), source enable, free airflow jets as direct L2S impulses (`RowAirflowStep` applies `ImpulseJacobian` per branch), rotary captures as `Declared` rows, `DrivenSurface` friction targets, tensile spans and cuts, retention release, finite-work admission, contact load sensors, zero body gravity in fixtures. Absent: any sleep state, timer or wake; prismatic arrival state (the servo drives at |d|/h at its target); a prismatic runtime target command (targets come from Fixed offsets and Directional selection); the revolute position drive; any `ExternalImpulse` producer; force regions; fracture holds; a mid-Run save (saves are of the authored scene; the command set has Pause and Resume only).

### Decisions

Decided 20 Dec 2026 by planner under owner delegation:
- **D1 Sleep state in the world body record.** Lanes at the body record's tail (Code Map), one source of truth for the committed read, candidate Discard, Reset (fresh admission) and Pause. The 8 free bytes at 152 cannot hold the phase, the count and the reference force and torque (32 bytes), so the stride grows to 192, a declared stride change of one record kind. Rejected: an engine store with Keep/Discard (a second copy of state the committed read needs anyway).
- **D2 `HoldsAwake` from row data.** L4 sets it when the row's Relax target is nonzero and the row is (a) `Rigid` with a `BudgetResolved` bound (any drive), (b) a `Coulomb`-bounded row (a `DrivenSurface`'s friction target; ordinary friction targets are 0), or (c) `Declared` with damping c > 0 (a rotary capture toward Ω included). Push targets (speculative −s/h, Push bias) and PostBounce targets are never read. Reasons: §5.3 names exactly these by softness and bound, and L5 then needs one bool. An arrived position drive's Relax target is 0 (D9), so it holds nothing awake. Only an active drive holds its island awake: the revolute drive row is emitted only while supplied (`JointRowAssembly`, `DriveMaxTorque > 0 && SupplyClosed`) and the prismatic one only while `MotorActive` (supplied, commanded, not self-locked), so an unpowered or locked drive with a nonzero target emits no row and its island can sleep (S3b starts from that state).
- **D3 L5 each substep, after L2S.** (1) Count: a body whose substep-start |v| and |ω| are below the thresholds adds one; otherwise its count is 0. (2) Apply requests: each addressed body wakes its whole component (counts reset). (3) DSU over every row (static bodies unmerged). (4) A component with any awake body is awake; its sleeping members wake. (5) An awake component falls asleep when every body's count is ≥ 240 and no row in it has `HoldsAwake`; the bodies' velocities are set to zero and each body's reference load is recorded at its first asleep substep (D7).
- **D4 Sleeping rows are kept, not solved.** L3 and L4 still generate them (poses are unchanged, so they regenerate the same rows and keys), so a woken island has its rows in the waking substep. The passes skip sleeping islands; each sleeping row commits its retained λ as its impulse and keeps its warm state; a woken island warm-starts from the retained λ. Reason: L8 observers and order 2's touch rows read committed impulses, so "sleeping sensors read their last committed loads" holds without any observer change.
- **D5 One integration loop.** `IntegrateBodies` loops over L5's awake-body list; a sleeping body is not touched, so its pose is unchanged exactly.
- **D6 Zero velocity at sleep.** The 0.008 m/s case (S9) requires it: a frozen pose with a nonzero committed velocity is incoherent on the committed read, and a woken body would resume a stale drift. §7's "no artificial rest-velocity snapping" governs awake bodies; sleep is §5.3's rule. Flagged as ruling R4 because a reviewer could read it as a conflict.
- **D7 Load-change wake.** At the end of L2S a sleeping body's net load is F = m·Δv/h and τ = I·Δω/h (world frame) from the substep's L2S velocity change; L5 restores its velocity to zero while it stays asleep. The reference F₀, τ₀ is recorded at the first substep after the body falls asleep, whose start velocity is zero (not on the transition substep), and is rewritten at every later sleep transition, so no stale reference survives a wake. It wakes (`LoadChange`) when |F − F₀| > 2⁻¹³(|F₀| + m·g_ref) or |τ − τ₀| > 2⁻¹³(|τ₀| + m·g_ref·r_body), g_ref = max(|g_body|, 9.81), r_body the radius of its collider bounding sphere about its centre of mass. A steady load (gravity, a held jet) never wakes; drag on a zero velocity is zero. The comparison is generic, so force regions and impulses inherit it.
- **D8 Requests address body handles.** A run control, supply change or drive command wakes the bodies of the row or source it changes (a drive's joint bodies, a surface's collider body, a source's frame); its effect on other bodies arrives through rows (DSU) or loads (D7). Producers: L2T (drive target and supply compared before overwrite, cuts, physical requests, finite-work admission); L2S (load change, the gas mass and shape edits waking the changed body and bodies whose colliders overlap the changed collider's box through `SpatialQueries`, a `DrivenSurface` source leaving 0); L8 (integrity break waking the bodies touching the broken collider).
- **D9 Position-drive arrival, one rule.** For the prismatic position servo: arrived when |d| ≤ 0.5 mm; leaves only when |d| > 1.0 mm or on a new command, new only when the selected target value differs from `PrismaticArrivalTarget`; v_close = 0 while arrived; at Run start (`DriveArrival.Pending` from admission) it is arrived after the first tick's commands iff |d| ≤ 0.5 mm. Self-lock and `Phase()` read the arrival state in place of `atTarget`. The bound is the existing 0.5 mm `ActuatorStopSlopMetres` (the Joint Rest Error), whose summary is corrected; retention and validation keep using it as the stop slop.
- **D10 Run controls wake on change.** "An edit or run-control command" wakes only when it changes a committed value, since the epics require that a re-sent target does not wake. Ruling R5 asks for one clarifying sentence in seam contract 2.
- **D11 Observers.** Touch, load, integrity and residence observers need no change: committed impulses (D4) and unchanged poses keep their readings. Order 2's C10 (a resting ball: one begin, no end over 2 s) holds while asleep.
- **D12 Velocity drives.** A revolute velocity drive's Relax target is its commanded speed; target 0 holds nothing awake (S3 control), any nonzero target does (S4).
- **D13 Committed read.** `PhysicsBodyRead` gains `BodySleepPhase Sleep`; the wire gains the lane in its padding and `BodyRead` gains the field; bindings are regenerated, never hand-edited.
- **D14 Guard.** S16 is a named architecture guard in `CSharpStaticGateTests`: the files `Rows/IslandSleep.cs` and `Rows/IslandPartition.cs` contain no `RowFamily.`, no `CuriousContraptions.Elements` and no identifier matching `Sleep(Enabled|Disabled|Off)`.
- **D15 Stack settling.** S1 replaces the restitution stack test (one scenario per row). Risk: within-tick substep peaks above 0.01 m/s can keep resetting the counts while per-tick motion is small. If S1 fails, the implementer first states the gameplay defect (a stack that never stops moving visibly, or never sleeps and costs time); widening the threshold is forbidden, and a solver change needs the defect named.

### Concurrency

ENGINE-CONTACT-OBSERVATIONS and ENGINE-SENSOR-VOLUMES are in flight on other lanes. This story's implementation starts from main after whichever of them has published, and merges main once after the other publishes, then runs the full round and approval on the merged SHA (parallel-lane rule). After the merge, the wire schema's generated C# and TypeScript are regenerated from the merged `.fbs`, never hand-merged. Shared files: `WorkshopPhysicsEngine.cs` (`AdvanceSubsteps`, `IntegrateBodies`, `MeasureContactLoads`, `CommitContactObservations`, `ApplyGuides`), `WorkshopPhysicsEngine.RowCapture.cs`, `CommitIntegrity` (moved to `WorkshopPhysicsEngine.ContactRows.cs` by contact observations), `WorkshopPhysicsEngine.Sensors.cs` (new in sensor volumes; read only), `PhysicsInteractionSnapshot.cs` (read only), `schemas/workshop_wire.fbs` and its generated bindings, `tools/e2e/workshop-wire.ts`, `PhysicsGpuAbi*.cs`, `PhysicsWorldLayout.cs`, `Rows/SolverDiagnostics.cs`, `RowKernelPerformanceFixtures.cs`, `ContactLoadSensorDeclaration.cs` (read only), `WorkshopGpuDevice.cs`, `RuntimeSources.props`, `WireConformanceTests.cs`, `CSharpStaticGateTests.cs`, and the records (deferred-work, the index, epics, TODO, sprint-status).

## Tasks & Acceptance

**Execution:**
1. Before-values on main at the start point: R1 tick time and bodies integrated per substep (8 × 8, 16 × 16, 32 × 32; harness under `.tools/engine-islands-sleep-evidence/`, 1 warm-up + 5 runs, Debug build).
2. G1: ABI lanes, committed read and wire field; `HoldsAwake`; `IslandSleep`, sleep-aware partition, passes and warm λ; awake-only integration -- S1, S4, S9, S10, S11, S12, S15, S16.
3. G2: every `WakeRequest` producer and the load-change comparison -- S2, S3, S7, S8, S13, S14, S17, S18.
4. G3: prismatic arrival -- S5.
5. Docs and records; after-values; maintainability gate; full round; one candidate commit through the hook.

**Acceptance Criteria:**
- AC1: Given each matrix row except those a ruling moves, when its test in the acceptance-to-test table runs on the candidate, then it passes, and each row's failure note names the defect it excludes.
- AC2: Given the element-free and forward-only gates, then S16 passes; no sleep-off symbol, second integration loop, second partition or retained `atTarget` rule exists; the eight design answers (Design Notes) hold on the diff.
- AC3: Given every existing test in the affected checks, then each passes unmodified, or its change is listed in the run log with the gameplay reason (a test that asserted awake motion of a resting body).
- AC4: Given the maintainability gate, then violations are 0 and no changed member exceeds max(baseline, threshold).
- AC5: Given the full local round, then failed 0 and skipped 0 in every project; the total is the merged basis plus this table's case count.
- AC6: Given R1, then tick time and bodies integrated per substep before and after are recorded in the run log with the device. Non-gating (playable-first rule); a regression is reported, not blocking.

## Spec Change Log

1. 20 December 2026, first plan.
2. 20 December 2026, planner revisions after the closing advisor pass (no acceptance cut): D2 states that only an active drive holds its island awake; S2 asserts the epics' capture outcome; S14 reads "persistent link tables" as the epics define them (thermal links, sensor occupancy) instead of tensile spans; S17 and S18 test the shape/mass and topology wakes D8 implements; S1 keeps ENGINE-RESTITUTION's point-speed assertion; S3's revolute 0 rad/s control is recorded as an explicit mapping; D7 takes its reference after the transition substep. Probes: no TypeScript or renderer mirror of the 160-byte body stride (the pose ring has its own 64-byte layout; every C# reader uses `PhysicsGpuAbi.BodyBytes`); the save format is the authored bundle (`BundleSchema`), with no Run state.
3. 20 December 2026, the coordinator's planning Scoped Pass and rulings (under owner delegation). R1, R2 and R3 are re-points, not cuts: this story delivers the generic wake path, and each moved row is an explicit acceptance line in its destination's epic contract and engine-stories-index row (the wrap row in ENGINE-JOINT-KINDS, the `ExternalImpulse` wake in ENGINE-IGNITION-BLAST, the region-entry wake of EL-089 in ENGINE-FIELD-FORCE), worded so the producer emits typed `WakeRequest`s and a test proves a sleeping body wakes; the substitutes here (struck bodies, airflow jets) stand, and this story's epics acceptance names them. R4 accepted: one sentence each in Physics Core §5.3 and §7 (entering sleep zeroes velocity; §7's prohibition applies to awake bodies). R5 accepted: the seam-2 sentence in architecture §2.2. R6 acknowledged, with the S3 revolute 0 rad/s mapping. D15 endorsed. Build order to keep the single merge small: L5 core, `HoldsAwake`, D9 arrival, record lanes and S16 first; wire field and committed read last. STOP only for a cut to acceptance, a docs/design conflict, an element-free violation, or a lesson outcome or causal order changed by sleep (a finding to report, never a tolerance change).

## Design Notes

**Element-free answers.** Behaviour: rest and wake of any body set. Reusable: one rule over the Row table and body velocities. Declared: thresholds are the design's; rows declare `HoldsAwake` from softness, bound and targets. Execution: L5 for state, L7 for skipped integration, L2T/L2S/L8 for requests. Ownership: the engine; no element adds a rule. Generality: every element that rests or wakes inherits it. Deleted: the memoryless servo target test, the all-bodies integration loop. Uncertain: rulings R1–R6.

**Ruling items for the coordinator** (all ruled 20 December 2026, Spec Change Log entry 3: R1–R3 re-pointed, R4 and R5 accepted with the docs sentences added, R6 acknowledged).
- **R1 (cut):** S6 moves to ENGINE-JOINT-KINDS, which owns the revolute position drive; arrival there follows D9.
- **R2 (cut):** `ExternalImpulse` has no producer; S3c and S5's disturbances use struck bodies, with the resulting offset read as a precondition. The `ExternalImpulse` wake case moves to ENGINE-IGNITION-BLAST, which inherits the cause.
- **R3 (cut):** force regions do not exist until ENGINE-FIELD-FORCE; S3d and S7's zero-gravity case use airflow jets, which prove the generic load-change wake. The owned row "waking sleepers on region entry" moves to ENGINE-FIELD-FORCE.
- **R4 (docs reading):** D6's velocity zeroing at sleep against §7's "no artificial rest-velocity snapping".
- **R5 (docs clarification):** D10's reading of "an edit or run-control command" in seam contract 2.
- **R6 (acknowledgement):** the body record stride change 160 → 192 and the wire field, both shared with the two in-flight lanes. No TypeScript or renderer mirror of the body stride was found (Spec Change Log entry 2); the implementer re-greps for literal 160-byte body offsets in tests before the change.

**Risks.** Creep and rest tests run with sleep and now discriminate awake creep only until sleep (AC3 audit). Waking with retained λ can over-push if loads changed while asleep (D7 wakes on any such change). The airflow couple needs two offset jets whose net force cancels (precondition read). L3 still pays for sleeping pairs (recorded by AC6). A sleeping drive's supply grants continue (L2T is unchanged).

## Verification

All dotnet commands export `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403` and the toolchain `PATH` in the same shell.
- `dotnet build CuriousContraptions.tests` (incremental), then `dotnet test CuriousContraptions.tests --no-build --no-restore --filter "FullyQualifiedName~IslandSleepTests|FullyQualifiedName~PositionDriveArrivalTests"` (scoped).
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`
- The full local solution round per [local test authority](../../docs/delivery-workflow.md#local-test-authority), once at the end.

### Acceptance-to-test table

In `CuriousContraptions.tests/IslandSleepTests.cs` unless named; case counts filled from the final list.

| Row | Test | Tolerance and defect |
|-----|------|-------|
| S1 | `WorkshopPhysicsLawRestitutionTests.StacksFallAsleepAndHoldStill` | Exact pose equality while asleep (interface invariant); asleep by the 10 s guard |
| S2 | `ARolledBallWakesASleepingStackAndTopplesIt` | Top box drop > 0.2 m (a standing stack drops 0) |
| S3 | `EachWakeCauseWakesItsIslandAndAResentTargetDoesNot` | Moved body displacement > 1 mm in 0.5 s (a sleeper moves 0) |
| S4 | `RowsWithANonzeroTargetKeepTheirIslandAwake` | Driven body still moving at 10 s |
| S5 | `PositionDriveArrival.ArrivalFollowsTheBoundWithHysteresis` (in `PositionDriveArrivalTests.cs`) | Precondition offsets in [0.6, 0.9] mm and [1.2, 1.8] mm |
| S6 | re-pointed to ENGINE-JOINT-KINDS (ruling R1) | — |
| S7 | `LoadChangesBeyondTheThresholdWakeAndSmallerOnesDoNot` | Each case at least 2.4× from its threshold (0.1 vs 0.244 mN; 0.005 vs 0.012 mN·m; 0.05 vs 0.120 mN), on both sides |
| S8 | `ASpeculativeRowWakesASleepingBoxBeforeImpact` | 1% of 2 kg·m/s (defect −1 kg·m/s) |
| S9 | `ASlowSliderStaysAwakeAndASlowerOneSleeps` | 0.12 m ± 10% (a slept slider travels < 0.01 m) |
| S10 | `AStackAboveTheAccurateLoadRatioSleeps` | Asleep by the guard |
| S11 | `ASleepingSensorReadsItsLastCommittedLoad` | Exact equality while asleep (last committed load contract) |
| S12 | `APowerLimitedDriveLeavesADistantSleepingIslandUnchanged` | 1% speed; exact asleep poses |
| S13 | `CutsReleasesAndAdmissionsWakeTheirBodies` | Fall > 10 mm in 0.5 s |
| S14 | `SensorOccupancySurvivesSleep` | Occupancy is a discrete read: no exit, no second entry |
| S15 | `ResetAndLoadStartAwakeAndSleepAgain` | Asleep by the guard |
| S16 | `CSharpStaticGateTests.SleepSourcesReadNoRowFamilyOrElement` | Named architecture guard |
| S17 | `ABoxFollowsADeflatingGasBodyThroughSleep` | 1 mm gap (defect: the radius change, tens of mm) |
| S18 | `ABreakingShelfWakesTheBoxAsleepOnIt` | Fall > 10 mm in 0.5 s (a floating box falls 0) |

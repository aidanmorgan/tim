# Run log: law-harness-supply-per-tick

Append-only run log of [the contract](../spec-law-harness-supply-per-tick.md). Raw output is under `.tools/law-harness-supply-per-tick-evidence/` (gitignored).

## E1 — entry and session environment (19 December 2026, implementation owner)

- Checkout `.claude/worktrees/design-solver-docs`, branch `law-harness-supply-per-tick`, at `7fe5f8b459775981c4781c0116397307a6a40e53` (published main); clean at entry.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): `node --version` v26.12.1; `dotnet --version` 10.0.403 (global.json 10.0.403, latestFeature); `wasm-tools` 10.0.114/10.0.100. Restore ran implicitly in the planning builds.
- Render: `_bmad/render/bmad-build-auto/design-solver-docs-b8902e4ecc87/63e374bd5b3db032b596/workflow.md` (steps 01, 02 and the spec template read).
- Policy read from this checkout: AGENTS.md, TODO.md, `docs/testing-guidance.md`, the loop protocol, the project engineering contract, both element-free guides, the scope entry `deferred-work.md#law-harness-supply-per-tick` and its related entries `#substep-grant-remainder` and `#store-paid-drive-branch`, Multi-Domain §1 (drive request, drive ledger, drive sources).

## E2 — reads and predictions (before any probe)

- **Harness path.** `LawWorld.Inputs(bool supplied)` (`WorkshopPhysicsLawTests.cs:517-527`) builds `PhysicsTickInputs(SupplyRoutes.Enables(scene), supplied ? SupplyRoutes.Paying(scene) : SupplyRoutes.Open(scene))` with `TransmissionClosed = timed && supplied` and `AirflowEnabled` at its authored value; `Step` (`:544-563`) computes it once before the tick loop. `SupplyRoutes.Paying(scene)` (`:1657-1659`) resolves `scene.SupplyGraph` at `PlacedParts.InitialElectrical(scene)`.
- **Device path.** Each Advance: `TickControlComposition.Compose(supply.Graph, controls, contactClosed, PhysicsGpuAbi.ReadElectrical(_committedWorld.Span), supply.Airflow, latch)` → `graph.Resolve` (`WorkshopGpuDevice.cs:184-189`; the graph is `scene.SupplyGraph`, `:122`). `Compose` also sets storage routes, airflow enable (gated by power), transmission closure and prismatic commands (`SupplyRoute.cs:454-498`); the harness keeps those as stated inputs (contract D2).
- **Route test.** `SupplyRoute.cs:374`: a source powers its routes when enabled and `Remaining.Value > 0`; `PhysicsElectricalRead.Available` uses the same test and feeds `CommittedSupply` and the ElectricalPowered event.
- **Callers (contract D3).** Manual loops that resolve once at the initial balances: `DriveLedgerGrantTests.cs:197`; `PrismaticRetentionTests.cs:77`, `:214`, `:272`, `:316`, `:418`, `:836`; `RevoluteDriveTests.cs:934`, `:1039`; `RevoluteDriveAdmissionTests.cs:61`; `ReverseTransmissionStateTests.cs:20`; `RowAssemblyTests.cs:255`, `:343`, `:388`, `:470`. Route tests left alone (the compile at a given read): `Compose(…, PlacedParts.InitialElectrical(…))` in `StateLatchTests`, `PoweredGateTests`, `PressurePlateTests`, `DirectionalPrismaticTests:190`, `WireConformanceTests:1104`.
- **Prediction P1 (item (a)).** A drive lane is debited λ·J·v_after (`DriveLedger.Debitable`), the covered debit at most the reserved share λ_cap(v_t + ε_v), so a drive below target spends less than its grant; the source offer is min(Available, P·dt) split by request. A battery paying only drives therefore keeps a remainder each tick and decays geometrically, never exactly 0. Exact 0 needs a lane debited its whole grant when that grant equals the balance: an electrical airflow receiver (its reserved work joins the payer's debits, `WorkshopPhysicsEngine.RowLedger.cs:86`) or a storage lane (credited and debited min(grant, Available)), or f32 underflow. `FiniteEnergyBalance` debited exactly its Available reads Display 0 (traced through Debit, FloorSplit, Down, Up).
- **Question for the impact probe (E4).** If P1 holds, no existing law Run reaches exact 0 on a drive-listed source, and the harness fix changes no existing outcome.

## E3 — staging probe (temporary test class, reverted)

Probe: an untracked `CuriousContraptions.tests/ScratchDrainProbe.cs` (deleted after the run), with a `LawScene` partial `ProbeEither` (a LogicGate Or node: each power source → gate PowerIn, one condition source → gate FirstIn, gate → the consumer's PowerIn; a consumer takes one PowerIn supplier). Rig: rotor box half 0.3 m, 10 kg (0.6 kg·m²), no gravity, continuous revolute with 15 N·m friction, `RevoluteDrive(6 rad/s, 20 N·m, 20 rad/s)`; battery A `LimitedSource`, battery B `Source(power: 120)`; the fan `ElectricalAirflow(nozzle, A, 4 N, 12 m/s)` (0.4 J a tick) on a 1,000 kg sphere receiver; `LawWorld.Step(240, supplied: true)` on the unchanged harness. Raw: `drain-stage.log`.

| Row | A | Drive / fan | Observed |
| --- | --- | --- | --- |
| loaded-drive | 60 W, 2 J | drive only | A 1.2187 J at t20, 2.24 mJ at t40, 5.0 × 10⁻¹¹ J at t60, 8.5 × 10⁻⁴⁴ J at t100, then 1.4 × 10⁻⁴⁵ J (smallest subnormal) debited 0 to t240; never 0. Rotor ramps 0.069 rad/s a tick (8.3 rad/s² = (20 − 15) N·m ÷ 0.6 kg·m²) to 6 rad/s by t100; B then pays 0.75 J a tick |
| fan-only | 60 W, 2 J | fan only | A debited 0.4 J a tick, 1.3 × 10⁻⁵ J at t5, exactly 0 at t6, debited 0 after (with A at 0.3 J: 0 at t1) |
| fan-and-drive | 60 W, 2 J | both | A 4.07 mJ at t20, 1.48 × 10⁻⁹ J at t40, 1.15 × 10⁻³⁷ J at t80, exactly 0 by t90 (underflow); rotor and B as loaded-drive |
| split-600 | 600 W, 1 J | drive only | rotor peaks about 1.02 rad/s at t15, 0 by t45; from t45 both batteries debited 0, A held at 10.7 mJ to t240, work flat at 3.337 J |
| fan-split-600 | 600 W, 1 J | both | rotor 0.31 rad/s at t15, 1.4 × 10⁻⁴⁵ rad/s from t30; A 14.9 µJ at t75, 2.0 µJ at t90, 3.5 × 10⁻⁸ J at t120, 3.4 × 10⁻¹⁵ J at t240 (fan only, B debited 0) |

- P1 confirmed: drive lanes alone never reach exact 0 (loaded-drive); exact 0 comes from a fan spending A's whole balance (fan-only) or by underflow (fan-and-drive). New: a stalled drive debits nothing, so A can hold a large balance indefinitely (split-600).
- Finding F1 (item (b); found by this probe, not predicted before it): the spent-lane case needs a closed route whose lane offers 0; at exact 0 the route opens, but a battery at dust (loaded-drive, 1.4 × 10⁻⁴⁵ J) keeps its route while its lane's G_sub rounds to 0. This corrects the tqc-A run log E18 claim that a zero lane at Resolve happens only for a source with no balance.
- split-600 explained by the ledger: B's rated share of the 3.33 J request (P_rated·dt = 20 N·m × (20 rad/s + ε_v) ÷ 120 Hz) is 0.556 J; its cap at the 6 rad/s target, 0.139 J per substep ÷ 6 rad/s × 480 Hz ≈ 11 N·m, is below the 15 N·m friction; B alone would offer min(1 J, 3.33 J) = 1 J (cap at F_max 20 N·m). Contract O4.

## E4 — impact probe (temporary engine instrumentation, reverted)

- Probe: `WorkshopPhysicsEngine.Supply.cs` `GrantTickSupply` called a static logger after `_ledgerProvision.BeginTick()`, writing DRAINED (committed balance exactly 0), DRAINED-LISTED (exactly 0 while a drive lists the source) and DUST-LISTED (below 2⁻¹⁸ of its initial balance while listed) once per source and stack frames. Reverted with `git checkout --` before any record edit.
- Run: full `CuriousContraptions.tests`, `--no-build`, 16 m 19 s: total 8,291, passed 8,277, failed 14, Skipped 0 (`probe-run.log`). Failures: `WorkshopPhysicsLawTests.TheShippedSolverNamesNoElement` (the probe's own line, `Supply.cs:119: element-specific code 'ElectricalSourceInitialEnergyOffset'`); the 10 `CSharpStaticGateTests`, 2 `WireSchemaGuards` and `GameFloatGuardTests.ProductionGameValuesHaveNoExplicitOrInferredDoubleCalculations` are the compiler-log guards that need `CSHARP_STATIC_GATE_BINLOGS` (the same 13 as tqc-A run log E2); only two messages read, the rest unconfirmed. Not evidence; phase 2's round with binlogs settles them.
- `drain-probe.log` (6 lines): DRAINED device source 0 initial 0.06 J (`ComposableSignalNodesTests.BothOscillatorsUsePostPhysicsAvailabilityWhenTheirEnabledSourceDepletes`); DRAINED device initial 60 J (`SourceStoreInstanceTests.TheStorePaysWithinItsPowerLimitAndNeverOverdrawsItsCommittedBalance`); DUST-LISTED `DriveLedgerGrantTests.AnEmptyingSourceIsNeverOverdrawn` (law Run via `LawWorld.Step`, labelled device by a stale stack; initial 0.5 J, 9.13 × 10⁻⁷ J); three lines from the scratch probe itself.
- Answer: no DRAINED-LISTED outside the probe, so no existing law Run reaches exact 0 on a drive-listed source. Limits: only drive-listed sources were logged for dust; device Runs and non-drive readers of `Available` (relevant to contract O1 (i)) were not probed. Contract impact list.

## E5 — coordinator decisions and the parity rig (19 December 2026, implementation owner)

- Decisions (coordinator, under the owner's delegation of 19 December): O1 (i) and O4 (i), each its own engine slice after this one (`engine-source-empty-threshold`, then `engine-drive-unmet-share-resplit`); this slice re-scoped to parity (D1, D3, a parity acceptance); the 19 December ruling's (a) and (b) reassigned to those slices; D2 and O2 accepted; O3 applied. Contract Spec Change Log.
- Records edited: `TODO.md` Next; `sprint-status.yaml` (this slice re-scoped, backlog rows for the two engine slices, basketball after them); `deferred-work.md` (`#law-harness-supply-per-tick` finding, reassignment and place; new `#engine-source-empty-threshold` and `#engine-drive-unmet-share-resplit`; `#test-quality-cleanup` and `#basketball-seam-flush` places); `docs/planning/invest/vertical-delivery.md` step 2, step 4 and cluster 1.
- Parity rig choice (contract D4). The coordinator's example, a fan draining a battery to exact 0, works only for a battery with no drive lane: by E3, any battery on a drive's PowerIn keeps a remainder each tick (the drive spends below its grant, and the fan's share of the battery's reservation shrinks with its balance), reaching 0 only by underflow (fan-and-drive, by tick 90). A gate condition pays nothing (`SupplyRoute.cs`, `PayingSources`: PowerIn only), so a battery that powers a fan and is a gate's condition drains as in E3 fan-only. When it reads 0 the gate's `Powered` rule fails (`Or(false, false)`) and the sources behind the gate leave the drive's paying list at the next tick's solve; the drive keeps its other route.
- Predictions for contract A1, before any run (rig: contract A1; drive, rotor, batteries and fan as E3):
  - A reads exactly 0 after tick 6 (E3 fan-only: 0.4 J a tick, 1.3 × 10⁻⁵ J after tick 5, 0 after tick 6); k = 6.
  - Ticks 1–6: the paying list is {B1, B2}; each lane requests half the drive's 3.33 J request (equal 120 W ratings) and is offered min(1000 J, 120 W × dt) = 1 J; the drive's work is settled over the two in proportion to their offers, so each is debited about half of it (tick 1 total about 7.2 mJ, E3 loaded-drive).
  - Tick 7 onward: the list is {B2}; B1 debited exactly 0; B2 offered 1 J, still above the drive's need (the rotor's cap stays at 20 N·m), so the rotor's motion is unchanged and B2 is debited the drive's whole tick work (about 0.08 J a tick at tick 7 rising to 0.75 J at 6 rad/s, E3 loaded-drive).
  - Old harness: B1 debited about half the tick work from tick 7 (about 0.04 J at tick 7), failing B1's exact 0 at tick 7 and B2's whole-work relation.

## E6 — planning review repairs (19 December 2026, implementation owner)

### Handled messages

- Owner, 19 December 2026, AskUserQuestion answer relayed by the coordinator: "E after elements (Recommended)": run the harness fix, the seam fix and B–D now, then elements; sub-slice E after the catalogue. Cited in TODO.md, sprint-status and deferred-work `#test-quality-cleanup`.
- Coordinator, planning review (Element-Free Fail `bad_spec`, Blind Hunter), items 1–8, decided under the owner's delegation; contract Spec Change Log.

### Composition reads (item 1)

- Device (`WorkshopGpuDevice.cs:174-190`): controls from `TickControlComposition.For(committed read, held run controls)` (each source's committed `Enabled`, the committed drive targets, held overrides); `contactClosed` from `FreezeEndpointContacts(graph, committed world)` (coordinate contacts read from committed actuator positions) or the activation network; the electrical read of the committed world; the airflow declarations; the latch from activation memory; `PhysicalRequests` from the activation network.
- Harness, what it can supply honestly: the committed electrical read, each source's committed `Enabled`, the declared drive targets, the airflow declarations. What it cannot (no activation network in a law scene): contact closure, latch memory, physical requests. Stated inputs: every contact closed (no law scene puts a contact node on a route; `DirectionalPrismaticTests`' two contacts have no PowerIn, so they are unpowered either way), latch `_ => false` (the old harness's airflow enable was `InitiallyEnabled`, the same as `InitiallyEnabled | false`), no physical requests (tests that inject one keep doing so).
- `supplied`: the device has no knob that opens every route while keeping electrical lanes paid; the device-real way to have no route closed is every source switched off (the source-enable run control). So `supplied: false` holds every source off. Precedent for per-tick composition in tests: `DeclaredPrismaticDriveTests.cs:848-850`.
- Not infeasible; no STOP.

### Caller table (items 3 and 4)

| Caller | Today | Change |
| --- | --- | --- |
| `LawWorld.Step` | `Inputs(supplied)` once before the loop | `Inputs(supplied, source)` inside the loop |
| `DriveLedgerGrantTests.cs:197` | `Inputs(supplied: true)` per tick | `Inputs(true, source)` per tick |
| `PrismaticRetentionTests.cs:77`, `:214` | `Closing(false, …)` once before a 120-tick loop; close no slot | inside the loop from `source`; outcome cannot change |
| `PrismaticRetentionTests.cs:272`, `:836` | per tick | `Closing(source, …)` per tick |
| `PrismaticRetentionTests.cs:316` | one Advance | `Closing(source, …)` |
| `PrismaticRetentionTests.cs:418` | `Closing(false, true)` once before a transport Stage loop | per Stage from the last committed world (the admitted world first) |
| `RevoluteDriveTests.cs:934`, `:1045` | `Paying(scene)` on the admitted world, one tick each | `SupplyRoutes.Compose(scene, admitted, true)`; the refused `[[0]]` list stays (interface refusal) |
| `RevoluteDriveAdmissionTests.cs:61` | `Closing(true)` on the admitted world, one tick | `RequireClosedRoutes(true)` then `Closing(world.Admitted, true)` |
| `ReverseTransmissionStateTests.cs:20` | `Paying(physics)` reused over three advances | composed from each advance's source |
| `RowAssemblyTests.cs:176`, `:255`, `:343`, `:388`, `:416`, `:470` | `Inputs(…)` for one captured tick | `Inputs(…, the captured world)` |
| `CarriedStateRollbackTests.cs:223` | `Inputs(false)` reused over several Stages | composed per Stage from the world before it |
| `TransmissionWindowTests.cs:36` | `Inputs(false)` for one captured tick | `Inputs(false, world.Admitted)` |
| `DirectionalPrismaticTests.cs:186-197` `ControllerFixture.Step` | resolved once, `_ => false`, `InitialElectrical` | `SupplyRoutes.Compose(_scene, _current, supplied) with { PrismaticCommands = [command] }` per tick (the held command is the fixture's stated input) |

Single-read route tests that stay: `PressurePlateTests:596`, `:823`; `StateLatchTests:402-458`; `PoweredGateTests`; `WireConformanceTests:1104` (no Advance loop).

### Impact listing with predictions (item 2), before any run

- Supplied law Runs (17 files; 50 sites): the composed fields that can differ from the old harness are drive routes, `TransmissionClosed`, `AirflowEnabled`, `StorageRoutes`, `PrismaticCommands` and the controls.
  - Drive routes: a source reaching `Remaining == 0` in a law Run: none (E4; DRAINED logged only device Runs). Predicted unchanged.
  - `TransmissionClosed`: `LawScene` declares no timed transmission (its builders never set `CloseSeconds`); compiled scenes stepped through `LawWorld` (`ClippedExtrusionTests`, `RowKernelDiagnosticsTests`, `WindmillAdmissionTests`, `WeightTests`, `HollowElementTests`, `GasRuntimeTests`) declare none predicted. Unchanged.
  - `AirflowEnabled`: electrical fans in supplied Runs (`RowKernelDiagnosticsTests` on `RowKernelPerformanceFixtures.DriveAndAirflow`, a 10⁶ J, 20 W source) stay powered for the Run. Unchanged.
  - `StorageRoutes`: `LawScene.StoreConsumer` is used only by `AirflowSupplyIntegrationTests`, whose inputs are hand-built. Unchanged.
  - `PrismaticCommands`: no `LawWorld` scene declares a directional drive (`DirectionalCompositionTests` and `LinearPusherTests` are device Runs); `DirectionalPrismaticTests` holds its command. Unchanged.
  - Controls: committed enables equal the authored ones while nothing switches a source; declared targets as before. Unchanged.
- Unsupplied law Runs (about 320 `Step` calls): every source held off. Drive routes stay open as before; storage none as before; `TransmissionClosed` false as before. Electrical airflow becomes unpowered: the one unsupplied Run with a paid electrical fan is `RotaryCaptureRowTests.BatteryCapture` (both rows); it moves to `supplied: true` (its rig declares no drive), predicted unchanged (the Disabled row stays unpaid by its authored enable). Readers of a source's committed enable or debit in unsupplied law Runs: none besides `BatteryCapture` (`ReadElectrical` users: E6 grep).
- U1 engine-side readers of a held-off source (greps, no runs):
  - `GrantTickSupply` (`WorkshopPhysicsEngine.Supply.cs:66-67`) writes the held enable into the world; `ElectricalSupply.Reserve` (`engine/gpu/ElectricalSupply.cs:20`) grants nothing from a disabled source, for every lane kind: airflow, drive and storage. Unsupplied law Runs have empty paying lists (the old `SupplyRoutes.Open`, the same as `Resolve` with every source off) and no storage routes, so only electrical airflow is affected (above).
  - The committed validator (`PhysicsGpuAbi.Electrical.cs:121`) caps a disabled source's debit at 0; nothing pays, so it holds.
  - `ElectricalPowered` edges (`EventRecordProducer.cs:111-117`, on `Available = Enabled && Remaining > 0`): a held-off source would emit an edge at tick 1, but the producer is compiled only by the device (`WorkshopGpuDevice`) and `SignalRouteTests`' own producer, never on `LawWorld`; the only law-adjacent test naming the event (`WorkshopReadTests`) names it in a comment. No law Run counts it.
  - `inputs.Logic` reaches only the presentation read (`PhysicsPresentationRead.cs:142`); unsupplied law Runs assert no gate output.
  - `ElectricalSourceRead.Available` readers among law tests: `RotaryCaptureRowTests` (moves to supplied), `RotaryAirflowRuntimeTests`, `LedgerProvisionTests` and `ContactWorkInstanceTests` read energy-store `Available` or step supplied, not a source's enable.
  - Admission writes each source's authored enable into the admitted world (`PhysicsGpuAbi.Electrical.cs:47`), so supplied Runs read the authored enables from tick 1 (`LawScene.Admit` and the `DeclaredPrismaticDriveTests:842-850` precedent both admit through `PhysicsGpuAbi.Admission`, `WorkshopPhysicsLawTests.cs:425`).
- Manual loops (caller table): no source drains in them; overrides removed are the values Compose produces (`TransmissionClosed` false with no timed transmission). Predicted unchanged.
- Composed inputs changing mid-Run: only through a source's `Remaining` or enable changing; neither happens in a law Run except A1. Criterion met by prediction; the phase-2 full round checks it, any change a finding with its gameplay reading.

### Device counterpart probe (item 6)

- Temporary test `CuriousContraptions.tests/ScratchDeviceDrain.cs` (deleted after the run; raw `device-drain.log`): Battery A (60 J at 0.01 and 0.005 charge, 60 W) on a Fan (`FanIntegrationTests.Fan(Supply.Electrical)`, id 8) and on Or gate G1's FirstIn; B1 (120 W) on G1's PowerIn; G1 and B2 (120 W) on Or gate G2's PowerIn; C on G2's FirstIn; G2 on a Motor (6 rad/s, 20 N·m); a tennis ball in the fan's reach (without a target the fan drew nothing, A debited 0, first attempt). Capacity 2 J was refused ("Invalid declared parameter value"); 60 J is admitted.
- Observed, 0.6 J: A debited 0.5 J at tick 1 and 0.1 J at tick 2, `Remaining` exactly 0 after tick 3 (k = 3); B1 and B2 each debited half the Motor work on ticks 1–3 (0.262 J at tick 1, 1.25 mJ a tick after); from tick 4 B1 exactly 0 and B2 the whole 2.5 mJ, equal to the Motor's tick work within 10⁻⁷ J; C 0 throughout. 0.3 J: k = 2, the same pattern. The probe ran 29 ticks; A1d's 120 are predicted to continue the post-k pattern (a free-running Motor at its target).
- The device expresses a gate-condition drain; A1d is stageable.

## E7 — narrow re-review repairs (19 December 2026, implementation owner)

### Handled message

- Coordinator, narrow re-review: Blind Hunter's 13 findings and Element-Free F1–F6 closed; Element-Free narrow Fail on D2's held overrides. Items R1 (one composition, no override of `Compose` outputs), R2 (enforce the contact assumption), R3 (sub-slice E on `vertical-delivery.md:29`), R4 (U1 ratified: switching every source off is device-expressible), R5 (floor basis), and two attributions, all "Decided 19 Dec 2026 by coordinator under owner delegation". Contract Spec Change Log.

### R1 reads: every `Closing(…, true…)` caller is device-expressible

- `RevoluteDriveAdmissionTests:61`: `Rotor(…)` declares one revolute drive and no other drive, so the scene has one drive slot; `Closing(true)` closed every slot, the supplied composition. No mask needed.
- `PrismaticRetentionTests:418` (`CreateWorld`): slot 0 is the slider (`scene.Prismatic(…)`, no `Drive`), slot 1 the shaft's revolute drive, auto-wired to the ample source (`LawScene.Admit`, `WorkshopPhysicsLawTests.cs:387-409`, wires only drives). Slot 0 has no consumer, so `Resolve` gives it an empty list whether flagged or not; `Closing(false, true)` equalled the supplied composition.
- `PrismaticRetentionTests:272`: slot 0 the slider (no drive), slot 1 the gate's prismatic drive (auto-wired to the ample source on `frame`), slot 2 the shaft's revolute drive (its own source on `shaftSupply`, `:260-261`). Two slots, two sources, so per-source enables express the mask: the gate's source held off while `tick < 120`, the shaft's held off when `release` (the device's `RunControlLane.SourceEnable`, `WorkshopRunControl.cs:14`). The test declares the gate's source explicitly (`LawScene.Source` defaults, `:331-332`, 1000 J and 100 W, are the auto-wired source's, `:401`) so it can name it by id.
- Callers closing no slot (`:77`, `:214`, `:316`, `:836`): every source held off, the unsupplied composition (U1).
- No caller needed a harness-only mask; no STOP.

### R1 reads: the directional command

- `Compose` takes the command from `Resolve` (`SupplyRoute.cs:349-350`): `Command(powered[positive], powered[negative])` (`:432-438`): both Conflict, positive only Positive, negative only Negative, neither Hold. A contact is powered when its PowerIn is powered and it is closed (`:392`). The fixture's contacts (100, 101) have no PowerIn today (`DirectionalPrismaticTests.cs:171-179`), so they were never powered and the fixture injected the command after composing; with the battery (node 104) wired to both PowerIn sockets and closure held per command, `Compose` produces each command itself.
- Predictions: supplied rows compose the command the fixture used to inject, unchanged outcomes. The unsupplied row (`[InlineData(PrismaticCommand.Positive, false, PrismaticDrivePhase.Unpowered)]`, `:17`) now composes Hold (every source off, so neither contact is powered); its asserted phase, Unpowered, follows from the drive having no paying source and is predicted unchanged. Any change is a finding with its gameplay reading.

### R2 reach

- Contact nodes in scenes stepped through the law harness: only `DirectionalPrismaticTests` declares them (grep of `SupplyNodeKind.Contact` across law-harness test files). Compiled scenes stepped through `LawWorld` declare no supply contacts (E6 listing). Predicted: no other law Run is refused; a refusal in the phase-2 round is a finding.

### Other predictions

- `PrismaticRetentionTests:272`: before, the gate's source stayed enabled with its slot unpaid until tick 120 and the shaft's stayed enabled with its slot unpaid when `release`; now each is held off for the same ticks. No lane draws on either source in those ticks either way; predicted unchanged.
- `PrismaticRetentionTests:77`, `:214`, `:316`, `:836`: sources held off instead of enabled with every route open; no electrical airflow or source read in those tests; predicted unchanged.

## E8 — final planning repairs (19 December 2026, implementation owner)

### Handled message

- Coordinator: Blind Hunter closed its five findings; Element-Free closed R1–R5 except N1. Items: N1 (the harness calls `TickControlComposition.For` itself), the `DirectionalPrismaticTests` unsupplied row's lost cause, and the `#docs-planning-graph-consistency` place line; all "Decided 19 Dec 2026 by coordinator under owner delegation". Contract Spec Change Log.

### N1 reads: `For` is callable from the harness with honest inputs

- `TickControlComposition.For(WorkshopRead committed, IEnumerable<(RunControlRow, RunControlValue)> held)` is `public static` (`engine/gpu/SupplyRoute.cs:456`); the test project already calls `TickControlComposition.Compose` (`DeclaredPrismaticDriveTests.cs:848`). `For` reads `committed.Electrical` (each source's `Enabled`) and `committed.DriveTargets.TargetSpeeds()`, and each held row's `Lane`, `LaneIndex` and value (`:458-468`); nothing else.
- `WorkshopRead` (`CuriousContraptions.Abstractions/WorkshopRead.cs:6`) has four required positional fields (`Epoch`, `Tick`, `PhysicalRevision`, `Bodies`); every other field is optional. The device decodes a committed world's read at `WorkshopGpuDevice.cs:259-264`: `Epoch` from the header epoch, `Electrical: sourceRead` where `sourceRead = PhysicsGpuAbi.ReadElectrical(bytes.Span)` (`:224`), `DriveTargets: PhysicsGpuAbi.ReadDriveTargets(bytes.Span)` (`:263`), `PhysicalRevision` from validation; its Advance check reads the header epoch and tick and `PhysicsGpuAbi.ReadPhysicalRevision` (`:128-130`). The harness uses the same decoders, and `PhysicsGpuAbi.ReadDynamicBodies` for `Bodies`. All four required fields are filled from the committed world, none invented.
- Held rows: `RunControlRow(RunControlId Id, GpuBodyId Owner, RunControlLane Lane, int LaneIndex, float Minimum, float Maximum, ElectricalSourceId Source)` (`RunControlValues.cs:48`); a SourceEnable row's lane index is its source in compiled order and its bounds are zero (`:44-47`). `RunControlLanes.Slot` gives the index from owner and source id (`WorkshopRunControl.cs:57-72`); `RunControlLanes.Resolves` and `BoundsAdmitted` (`:20-41`) validate a row; `RunControlValue.Of(ElectricalEnable)` builds the value. Law scenes compile no run-control table, so the harness assigns held-row ids in held order; `For` does not read them.
- Validation: the device calls `controls.Validate(supply.Sources, supply.Drives)` (`WorkshopGpuDevice.cs:134`) with `Sources = scene.Electrical.Sources.Length` and `Drives = scene.RevoluteDrives.Length` (`:122`); `WorkshopTickControls.Validate(int, int)` is public (`TickControlValues.cs:17`).
- No STOP: nothing needs a production change or a value the harness cannot decode.

### Directional fixture: the unsupplied row keeps its cause

- `ServoCommands.cs:72-75`: `lockNow = SelfLock && (!SupplyClosed || !commanded || atTarget)`; `MotorActive = SupplyClosed && commanded && !lockNow`; `Phase` returns Unpowered when `!SupplyClosed` (`:86`). The row (`DirectionalPrismaticTests.cs:17`) must reach this with `commanded` true, which needs Positive composed while the drive is unsupplied. Under the STOP #4 wiring (contacts fed by the drive's battery, every source off) the contacts lost power and `Compose` gave Hold, so the row passed whether or not `MotorActive` checked supply.
- Repair: a second source on the frame powers the two contacts' PowerIn; the drive's battery feeds only the consumer; the unsupplied row holds only the drive's battery off. Predictions per row (the joint starts at its lower limit 0, travel 0 to 2 m, `DirectionalPrismaticTests.cs:164`):
  - Hold, supplied: contacts open, Hold; `lockNow` by `!commanded`; Holding.
  - Conflict, supplied: both closed, Conflict; `commanded` false; Conflict.
  - Positive, drive's battery off: 100 closed and powered by the control source, Positive; `SupplyClosed` false, so `lockNow`; Unpowered. Catches a motor that runs on command without supply.
  - Negative, supplied: 101 closed, Negative; at the lower stop, `atTarget`, `lockNow`; Holding.
- The control source pays nothing (contacts have no consumers), so its balance stays at capacity; no row reads it.

## E9 — planning approved; phase 2 (19 December 2026, implementation owner)

### Handled message

- Coordinator: planning approved (Element-Free Scoped Pass on N1, D1 and D2 item 1; Blind Hunter closed with no new findings). Implementation notes: the directional fixture's new ids raise its counter; keep `DriveTarget` as `with` after Compose; write predictions before any run; any outcome change in the full round is a finding with its gameplay reading. Contract status set to in-progress.

### Implementation choices (before any run)

- `DirectionalPrismaticTests` fixture: control source 105, its node 106, next-identity counter 107.
- `PrismaticRetentionTests:272`: the gate's source declared explicitly on the frame (`scene.Source(frame)`, the auto-wired source's 1000 J and 100 W); the held enables are rebuilt each tick (gate source off while `tick < 120`, shaft source off when `release`); `RequireClosedRoutes(None, release ? [1] : [1, 2])`.
- `RevoluteDriveTests:1045`: driven rows compose (closed: `Held(true)`; open: `Held(false)`); the undriven closed row keeps its hand-built `[[0]]` inputs (the refusal under test).
- `LawScene` builders added: `NodeOf(source)`, `Gate(owner, operation, condition, powerIn…)`, `Contact(owner, supplier)`, `ConsumerFedBy(owner, supplier, drives…)`, each resolving nodes by explicit id with no branching.
- New tests: A1 (law Run) and A1d (device Run) in `DriveRequestSplitTests`; H1 in `WorkshopPhysicsLawTests` (refusal plus the held-closure control in one Fact).

### Predictions (before any run)

- Build: compiles with 0 warnings (the caller edits compiled once with 0 errors before the new tests were added).
- Counts: `CuriousContraptions.tests` 8,288 + 3 = 8,291; solution 9,142 + 3 = 9,145; 0 failed, Skipped 0.
- Existing tests: every outcome unchanged (E6 and E7 impact listing). The four `DirectionalPrismaticTests` rows as E8.
- A1: k = 6 (A's `Remaining` exactly 0 after tick 6); B1 and B2 each debited about half the drive work on ticks 1–6; from tick 7 B1 exactly 0 and B2 the whole tick work (about 0.08 J at tick 7, rising), within 0.1 mJ + 10 %.
- A1d: k = 3; B1 and B2 each 0.262 J at tick 1 and 1.25 mJ on ticks 2–3; from tick 4 B1 exactly 0 and B2 the Motor's 2.5 mJ tick work within about 10⁻⁷ J.
- H1: `LawWorld.Step(1, supplied: true)` throws "Setup precondition: contact node {id} has no held closure." before the observer runs; held closed, the composed slot 0 lists the source and one tick spins the rotor; held open, slot 0 lists none and the rotor stays at rest.

## E10 — affected run: observations against predictions (19 December 2026, implementation owner)

- Build: the test project compiled with 0 warnings and 0 errors (incremental Debug builds).
- Affected run (the 12 touched classes plus H1, `--no-build`): 273 total, 270 passed, 3 failed, Skipped 0 (`affected.log` in the scratchpad):
  - `PrismaticRetentionTests.OrdinaryContactBlocksTravelAndClearingItResumes(release: True)` (`Expected: Retained, Actual: Releasing` at the resumed read) and `(release: False)` ("Cleared inward travel permits winding near the .8 m stop.");
  - `PrismaticRetentionTests.EmptyRequestExpiresAndUnknownTargetIsATypedRefusal` (the later charge's `Compression > .3` false).
- Prediction missed (E7 "predicted unchanged" for `:272` and `:316`). Cause: a held source enable is committed. `TickControlComposition.For` starts each source's enable from the committed read and overwrites it with a held row (`engine/gpu/SupplyRoute.cs:460-466`), and the engine writes the tick's `SourceEnable` into the world's electrical lanes (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs:66-67`), so the next tick's read carries it; a source held off stays off until a tick holds it on. That is the device's own behaviour (a source-enable run control persists until set again), so it is not a product defect. Gameplay reading: in the device, a battery the player switched off stays off until switched back on. The old harness never switched a source off: it kept the authored enables and opened the routes, so nothing persisted; the new harness commits Disabled.
- The same mechanism applies to every `supplied: false` Step: every source is committed Disabled from tick 1. Any outcome change in an unsupplied law Run in the full round is to be read against it first and reported as an A2 finding with its gameplay reading, not repaired by adding switch-on ticks. In `:272` the gate's source, held off until tick 120 and then merely not held, stayed off, so the gate never cleared the obstacle (and, when not releasing, the shaft never wound on); in `:316` the follow-on paid charge started from a world whose sources the request tick had switched off.
- Repair (test staging only, D2 item 1): `:272` holds both enables every tick (gate off before tick 120 and on from then; shaft off when releasing, on otherwise); `:316` adds one tick holding every source on (`HeldControls.EverySourceOn`, added beside `EverySourceOff`) before the paid charge. No bound or assertion changed. Rerun: `PrismaticRetentionTests` 25 passed, 0 failed, Skipped 0. Other chained `LawWorld` continuations (`rg -n "new LawWorld\("`): none continues a supplied Run from a world an unsupplied tick switched off.
- Observed against predictions (both runs' output lines):
  - A1: k = 6 (predicted 6); tick 1 B1 and B2 each 3.6169 × 10⁻³ J (equal halves, as predicted); tick k B1 3.2552 × 10⁻² J (> 0); tick 7 B1 exactly 0 and B2 7.6676 × 10⁻² J against drive work 7.6676 × 10⁻² J (predicted about 0.08 J).
  - A1d: k = 3 (predicted 3); tick 1 B1 and B2 each 0.26215 J (predicted 0.262); tick k B1 1.2500 × 10⁻³ J (predicted 1.25 mJ); tick 4 B1 exactly 0 and B2 2.5002 × 10⁻³ J against Motor work 2.5002 × 10⁻³ J (predicted 2.5 mJ).
  - H1: passed as predicted.
  - `DirectionalPrismaticTests`: the four rows passed as E8 predicted (Hold/Holding, Negative/Holding, Positive unsupplied/Unpowered, Conflict/Conflict).
- `DriveRequestSplitTests` takes an `ITestOutputHelper` so the shared parity assertion writes k and the discriminating ticks' debits.
- After the advisor's review: the shared control now runs ticks 1 to k (B1 and B2 both debited at k too), as the approved A1 reads; rerun 2 passed.

## E11 — full local round: STOP (19 December 2026, implementation owner)

- Command: the documented compiler-proof block (`docs/delivery-workflow.md#reproducible-local-verification`) under `caffeinate -i`, `CSHARP_STATIC_GATE_BINLOGS` set, five binlogs written (playtest, solution, web, check-staged-tests, verify-policy), then the deferred-filter solution test. Env log: HEAD `7fe5f8b459775981c4781c0116397307a6a40e53` plus the uncommitted candidate (status listed in `full-round/env.log`), SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built.
- Totals: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, all passed; CuriousContraptions.tests 8,291 total (predicted 8,291), 8,256 passed, 35 failed, Skipped 0; solution 9,145 (predicted 9,145). The compiler-log guards passed. A1, A1d, H1, the `DirectionalPrismaticTests` rows and the two repaired `PrismaticRetentionTests` Runs passed.
- Every one of the 35 failures is thrown inside `SupplyRoutes.Compose` by `PhysicsGpuAbi.ReadDynamicBodies` (`engine/gpu/PhysicsGpuAbi.cs:190-216`), which the harness calls only to fill `WorkshopRead.Bodies`, a required field `For` never reads (N1): 33 "Invalid generic physical time" (the read refuses a header whose tick exceeds the profile's run tick limit or whose source ordinal is not tick × substeps; for example `WorkshopPhysicsLawSensorWorkTests.PreviousOccurrence` writes the header source ordinal to stage an earlier occurrence, and Runs longer than the device's 30 s Run limit, 3,600 ticks at 120 Hz (`WorkshopGpuProfile.RunTickLimit`, `CadenceValues.cs:79`), such as the minute-long rest Runs, step past it), 1 "Physical vector is non-finite or exceeds its admitted magnitude" (`WorkshopPhysicsLawTests.SpeedsBeyondTheEnvelopeClamp…`, which injects out-of-envelope speeds to test the engine's clamp), 1 "Canonical body axis exceeds admitted profile" (`ClippedExtrusionTests.RetractionRemovesBothMidspanContactAndCommittedQuery(retracting: True)`). Tests: `RowKernelLoadRatioTests.ASphereInAWedge…` (16 rows), `WeightTests.AFlatTorusRests…` (4), `RowKernelRestRunTests` (11 rows over 6 methods), `WorkshopPhysicsLawFrictionTests.AStackOnARamp…`, `WorkshopPhysicsLawSensorWorkTests.CooldownEligibility…`, `WorkshopPhysicsLawTests.SpeedsBeyondTheEnvelope…`, `ClippedExtrusionTests.Retraction…` (1 row).
- Reading: no gameplay outcome changed; these engine-law Runs stage worlds outside the device read's admitted envelope (header state, run length, injected speeds) on purpose, and the approved N1 decodes every required `WorkshopRead` field with the device's validating decoders, so the harness refuses them before any physics runs. The E6 and E7 impact listing missed it because it considered only composed fields, not the read's own validation. Not repairable inside the approved contract without changing N1's "every required field decoded from the committed world, none invented", which the Element-Free reviewer ratified; STOP for the coordinator's decision. No candidate commit made; the tree is uncommitted and frozen at the round.

## E12 — coordinator decision (b): `For` narrowed (19 December 2026, implementation owner)

### Handled message

- Coordinator, decided 19 Dec 2026 under owner delegation for engine design: option (b), narrow `TickControlComposition.For` to the electrical and drive-target reads; every caller updated, no overload; the harness builds no `WorkshopRead`. The persistence deviation is ratified. Then a full round, the raw evidence moved to `.tools/law-harness-supply-per-tick-evidence/`, one candidate commit. Process slips noted (the sleep-loop Monitor, validating after a write); neither repeats. Contract Spec Change Log.

### Change

- `engine/gpu/SupplyRoute.cs`: `For(PhysicsElectricalRead electrical, PhysicsDriveTargetRead driveTargets, held)`; body unchanged apart from reading the two parameters.
- Callers (`rg -n "TickControlComposition\.For\("`): production `engine/gpu/WorkshopSimulation.cs` ×3 (`source.Electrical, source.DriveTargets`); tests `DeviceDiscardRetryTests`, `EventRingProducerTests` ×2, `WorkshopGpuDeviceTests`, `ComposedPhysicalSignalTests` ×2, `RevoluteDriveTests:103`, `RowKernelPerformanceFixtures`, and the harness's `SupplyRoutes.Compose` (`ReadElectrical`, `ReadDriveTargets`; the `WorkshopRead` construction and its `ReadPhysicalRevision` and `ReadDynamicBodies` calls deleted).
- Incremental solution build: 0 warnings, 0 errors.

### Predictions (before any run)

- The 35 E11 failures pass unchanged: the refusal came only from the deleted `ReadDynamicBodies` call, and the composed inputs are the same values (`For` reads the same two reads).
- The production callers compose the same controls (same reads, same body), so device Runs are unchanged.
- Affected set (E10's classes, the 35's classes and the `For` callers' classes): 0 failed, Skipped 0.
- Full round: CuriousContraptions.tests 8,291 and solution 9,145, 0 failed, Skipped 0.

## E13 — observations: affected run and full round 2 (19 December 2026, implementation owner)

- Affected run (E10's classes, the 35's classes, the `For` callers' classes and `RowKernelDiagnosticsTests`, `--no-build`): 552 total, 552 passed, 0 failed, Skipped 0. The 35 E11 failures pass, as predicted.
- Full round 2: the same compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS` (five binlogs). Env: HEAD `7fe5f8b459775981c4781c0116397307a6a40e53` plus the uncommitted candidate, SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built. Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,291 (predicted 8,291); total 9,145 (predicted 9,145); 0 failed, Skipped 0 in every project.
- `git diff --check 7fe5f8b4` clean; maintainability gate PASS (0 violations).
- Raw evidence moved from the scratchpad to `.tools/law-harness-supply-per-tick-evidence/` (local, git-ignored): `affected-1.log` (E10), `affected-2.log` (this entry), `full-round-1/` (E11: `env.log`, `test.log`, `build-*.log`, `restore*.log`), `full-round-2/` (this entry), beside the planning probes' `device-drain.log`, `drain-probe.log`, `drain-stage.log` and `probe-run.log`.
- Edits after full round 2: records only (this entry, the contract's Auto Run Result, `sprint-status.yaml`).

## E14 — review round 1 fixes on `6bf7e4d1` (19 December 2026, implementation owner)

### Handled message

- Coordinator: fix every review round 1 finding in one batch, amend the candidate (one commit on `7fe5f8b4`), run an incremental build, an affected run of the touched classes and the full round; one Review Triage Log entry; each fix recorded here. Also (coordinator decision, 19 Dec 2026, under owner delegation): merge `engine-source-empty-threshold` and `engine-drive-unmet-share-resplit` into `engine-drive-source-settlement`.

### Fixes

1. `DriveRequestSplitTests.AssertConditionDrainParity`: every post-k tick asserts the direct source debited more than 0 beside the 0.1 mJ + 10 % match; tick k + 1's drive work must be at least `DiscriminatingWork` = 0.67 mJ (10⁻⁴ + 0.1·W ≤ 0.25·W). The tick-k boundary assertion is deleted (the control loop covers k); A1's comment now reads "within half the gap, a quarter of the tick work".
2. A1d resolves the Motor's revolute index: the drive whose joint's body B roots at the Motor, then `Array.FindIndex(revolutes, r => r.Id == motorJoint)`, passed to `ReadRevoluteState`.
3. `DirectionalPrismaticTests.ControllerFixture.Step` holds `(_drive, Enabled)` when `driveSupplied`, `(_drive, Disabled)` otherwise; doc comment updated (a held enable persists).
4. `RevoluteDriveTests.TheEngineRefusesAClosedSupplySlotWithoutADeclaredDrive`, driven row: `world.RequireClosedRoutes(HeldControls.None, 0)` on the admitted world before any tick (D4). A first placement after the open tick was moved before it on self-review, with the `Compose` refusals rewritten from single-pass `foreach … throw` loops to `if (… FirstOrDefault(…) is { … }) throw`; the full round started before that was stopped and relaunched. Rerun after the move: the changed tests (`RevoluteDriveTests.TheEngineRefusesAClosedSupplySlotWithoutADeclaredDrive`, H1, H2, `DirectionalPrismaticTests`, `DriveRequestSplitTests`), 31 passed, 0 failed, Skipped 0.
5. New Theory `WorkshopPhysicsLawTests.TheLawHarnessRefusesWhatItCannotComposeAsTheDeviceDoes` (H2), five rows: `NonContactClosure`, `UnreachedSlot`, `MissingSlot`, `EndpointContact`, `AirflowLatch`, each asserting the exact setup-precondition message and no observed tick. `LawWorld.RequireClosedRoutes` refuses an out-of-range slot with "Setup precondition: drive slot {slot} does not exist; the scene has {n} drive slots."
6. `SupplyRoutes.SourceEnableRow`: the unreachable `Resolves`/`BoundsAdmitted` refusal deleted.
7. `SupplyRoutes.Compose` refuses a coordinate-endpoint contact node and an airflow source with an `Enable` latch, each with a typed setup-precondition message, before the contact checks; the `_ => false` latch projection is removed (`Compose` is called without it, so a latched source could never be composed silently); doc comment states all four refusals. Builders for the negative rows: `LawScene.EndpointContact(owner, supplier, joint, endpoint)` and `LawScene.Latch(airflowId, enable)` (by id, no branching).
8. Contract: Never annotated with decision (b); D1 rewritten to `For(electrical, driveTargets, held)` with the refusals; D2 items 2 and 3; I/O matrix rows for the new refusals; Code Map tier "engine, with production code"; owned files extended with decision (b)'s and this round's files.
9. Contract acceptance table cites this entry and full round 3; H2 row added.
10. Contract out-of-scope line names `AirflowSupplyIntegrationTests:28-29`, `:73-75` and `WorkshopPhysicsEngineTests.StepWorld` (`:559-561`) as engine-input fixtures; the check is in `engine-drive-source-settlement`'s entry.
11. Records: the merged `engine-drive-source-settlement` entry in deferred-work (both rules, all evidence, both takeovers, the F1 check; rule 1 lands first inside the slice); TODO Next, sprint-status, `vertical-delivery.md` step 2 and cluster 1, the contract's O1, O4, Scope, O3 and Attributions lines, the law-harness and basketball-seam-flush entries and the test-quality-cleanup place line.

### Incremental build and affected run

- Incremental build of the test project: 0 warnings, 0 errors.
- Affected run (`DriveRequestSplitTests`, `DirectionalPrismaticTests`, `RevoluteDriveTests`, `WorkshopPhysicsLawTests`, `PrismaticRetentionTests`, `AirflowGeneralityTests`, `AirflowRuntimeTests`, `RotaryAirflowRuntimeTests`, `ContactWorkInstanceTests`; `--no-build`): 345 total, 345 passed, 0 failed, Skipped 0. This run was made before these predictions were written; it is reported as observed, not as a prediction check.
- Parity output (detailed logger): A1 k = 6, tick k + 1 direct 7.6676 × 10⁻² J, drive work 7.6676 × 10⁻² J (floor 6.7 × 10⁻⁴ J); A1d k = 3, tick k + 1 gated 0, direct 2.5002 × 10⁻³ J, drive work 2.5002 × 10⁻³ J. Both clear the floor. A1d's work is the same as with the drive index (E13), so the two indices coincided in this scene; the fix removes the dependence on that order.

### Verification greps (output recorded before the full round)

- `rg -n "InitialElectrical|SupplyRoutes\.Paying|\.Inputs\(|\.Closing\(" CuriousContraptions.tests`: hits `RevoluteDriveAdmissionTests:63`; `PressurePlateTests:596`, `:823`; `TransmissionWindowTests:36`; `WorkshopPhysicsLawTests:1416` (H1), `:1468` (H2's non-contact row); `PrismaticRetentionTests:83`, `:219`, `:285`, `:330`, `:343`, `:443`, `:856`; `PlacedParts.cs:14` (the declaration); `StateLatchTests:402-404`, `:416`, `:419`, `:458`; `RowAssemblyTests:176`, `:255`, `:343`, `:388`, `:416`, `:470`; `PoweredGateTests:218`, `:219`, `:232`, `:251`, `:254`, `:256`; `RevoluteDriveTests:1041`; `CarriedStateRollbackTests:226`; `DriveLedgerGrantTests:197`; `WireConformanceTests:1104`. Single-read route tests or per-tick calls inside Advance or Stage loops; no `SupplyRoutes.Paying`, no `.Closing(`.
- `rg -nU "with\s*\{[^}]*(PrismaticCommands|DriveSources|TransmissionClosed|AirflowEnabled|StorageRoutes)" CuriousContraptions.tests`: no hit.
- `rg -n "TickControlComposition\.For\(" --type cs .`: production `engine/gpu/WorkshopSimulation.cs:292`, `:660`, `:665`; tests `EventRingProducerTests:392`, `:418`, `WorkshopGpuDeviceTests:316`, `WorkshopPhysicsLawTests:1846` (the harness, the only call there), `DeviceDiscardRetryTests:266`, `ComposedPhysicalSignalTests:381`, `:386`, `RevoluteDriveTests:103`, `RowKernelPerformanceFixtures:207`. No other signature.
- `rg -n "\.Enabled|DriveTarget\s*=|ReadDriveTargets|TickControlComposition\.For" CuriousContraptions.tests/WorkshopPhysicsLawTests.cs`: `:248`, `:267` (`SensorParticipation.Enabled`), `:331`, `:448` (the `LawScene` source declarations), `:1807` (`EverySourceOn`'s enable value), `:1819` (`SupplyRoutes.Enables`, the authored-enable list for hand-built kernel-fixture inputs, out of scope; the contract's N1 is scoped to `Compose`, `SourceEnableRow` and `HeldControls` accordingly), `:1822` (doc comment), `:1846` (the harness's one `For` call, with `ReadDriveTargets(committed)`). The composition reads no `.Enabled` and assigns no `DriveTarget`.
- `rg -n "SupplyRoutes\.(Enables|Open)" CuriousContraptions.tests`: `WorkshopPhysicsLawCylinderTests:1929`, `FiniteWorkResponseTests:38`, `:131`, `FiniteWorkActuatorRowTests:340`, `CannonIntegrationTests:400`, `AirflowShaftRatingTests:64`: hand-built kernel-fixture inputs, out of scope as stated.

### Predictions (before the full round)

- Full round 3: CuriousContraptions.tests 8,296 (8,291 + H2's five rows); the other projects unchanged (WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374); total 9,150; 0 failed, Skipped 0. No outcome change: the only behaviour-affecting edits are refusals no existing law scene triggers (no law scene declares an endpoint contact or a latched airflow source; the affected run passed) and `ControllerFixture` holding an `Enabled` enable its battery already commits.
- Builds 0 warnings; `git diff --check 7fe5f8b4` clean; maintainability PASS.

### Observations: full round 3

- The compiler-proof block of `docs/delivery-workflow.md#local-test-authority` under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS` (five binlogs: playtest, solution, web, check-staged-tests, verify-policy). Env: HEAD `6bf7e4d1` plus the uncommitted round 1 fixes, SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,296 (predicted 8,296); total 9,150 (predicted 9,150); 0 failed, Skipped 0 in every project. All predictions met.
- `git diff --check 7fe5f8b4` clean; maintainability gate PASS (0 violations).
- Raw evidence in `.tools/law-harness-supply-per-tick-evidence/` (local, git-ignored): `affected-3.log`, `parity-output.log`, `full-round-3/` (`env.log`, `test.log`, `build-*.log`, `restore*.log`).
- Edits after full round 3: records only (this section, the contract's Auto Run Result).

## E15 — SnapshotApproval and publication (19 December 2026, implementation owner)

- Handled message (coordinator): SnapshotApproval on `50452205` passes, conditional on the maintainability gate on the clean tree; then publish by SHA, fast-forward only, and record the receipt in a records-only commit.
- Maintainability gate on the clean tree at `504522050a434c9222c7fed23a23753f64a90c85` (`git status --short` empty), raw output `.tools/law-harness-supply-per-tick-evidence/full-round-3/maintainability.log`: "PASS canary reported for every metric; test-project canary not reported"; "PASS coupling canary reported every strength and rule; controls clean; test project excluded"; "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0"; "Maintainability gate (CA1505 index >= 20, CA1502 complexity <= 25, balanced coupling; test projects excluded): violations=0 (metrics=0, coupling=0). PASS".
- `git ls-remote origin refs/heads/main` before: `7fe5f8b459775981c4781c0116397307a6a40e53`. `git merge-base --is-ancestor 7fe5f8b4 50452205`: true. `git push origin 504522050a434c9222c7fed23a23753f64a90c85:refs/heads/main`: `7fe5f8b4..50452205`. `git ls-remote origin refs/heads/main` after: `504522050a434c9222c7fed23a23753f64a90c85`. The local `main` ref is untouched.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October).
- Records in the receipt commit: the contract (status done, Publication receipt, Auto Run Result), this entry, `sprint-status.yaml` (done), the deferred-work status line and `TODO.md` Next.

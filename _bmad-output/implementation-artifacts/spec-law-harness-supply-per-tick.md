---
title: 'Law harness composes its tick inputs as the device does, every tick'
type: 'bugfix'
created: '2026-12-19'
status: 'done'
baseline_revision: '7fe5f8b459775981c4781c0116397307a6a40e53'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: []
deferred: []
---

# law-harness-supply-per-tick

Sprint key `law-harness-supply-per-tick`: the law harness composes each tick's inputs through the device's composition, from the committed world ([its scope](deferred-work.md#law-harness-supply-per-tick); owner decision 18 December 2026; re-scoped by the coordinator on 19 December 2026 under the owner's delegation, Spec Change Log). Run log: `run-logs/spec-law-harness-supply-per-tick.md`.

<intent-contract>

## Intent

**Problem.** The law harness builds its tick inputs once per Run (`LawWorld.Inputs`, `CuriousContraptions.tests/WorkshopPhysicsLawTests.cs:517-527`): drive routes resolved at the authored balances (`SupplyRoutes.Paying`, `:1657-1659`), timed transmissions closed whenever supplied, airflow at its authored enable, no storage routes and no prismatic commands. Manual-loop law tests do the same. The device composes all of these every tick from the committed world (`WorkshopGpuDevice.cs:184-190` → `TickControlComposition.Compose`, `engine/gpu/SupplyRoute.cs:472-497`), where a source whose `Remaining` is 0 powers nothing (`SupplyRoute.cs:374`; [Multi-Domain §1, drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger): "Empty sources open downstream routes at the next tick's supply solve"). A law Run whose supply changes mid-Run keeps inputs the device would have recomposed: a second rule.

**Approach.** One composition: every harness tick's inputs are `TickControlComposition.Compose` on the world before the tick, unmodified, with held controls the device can express (D2) where the device reads its run controls or its activation network. `LawWorld.Step` composes inside its tick loop; every manual loop composes inside its Advance loop from the world before each tick; the once-per-Run path is deleted. One law Run and its device counterpart show a paying list changing mid-Run under the current exact-zero rule.

## Boundaries & Constraints

**Always:**
- One composition rule: `TickControlComposition.Compose`, the code the device runs, on the committed electrical read; no harness-only rule, no second path, no retained `SupplyRoutes.Paying(scene)` or `Closing`, one-argument `Inputs`, optional parameter or overload.
- No write after `Compose` to `PrismaticCommands`, `DriveSources`, `TransmissionClosed`, `AirflowEnabled` or `StorageRoutes`. A test may hold `DriveTarget` with `with`, because `Compose` copies `controls.DriveTarget` (the device's held `RevoluteDriveTarget` control replaces the committed target the same way), and may add `PhysicalRequests`, which the device adds after `Compose` (`WorkshopGpuDevice.cs:189-190`).
- The tests follow `docs/testing-guidance.md`: Runs over built views, observables, failure notes with the defect's predicted value, cited literals, no production constants or formulas as oracles.

**Never:**
- Fit a tolerance to a changed outcome; a law Run whose outcome changes is a finding reported with its gameplay reading before any test is changed.
- Change production code, the source-empty rule or the rating split (both [`engine-drive-source-settlement`](deferred-work.md#engine-drive-source-settlement)). Amended by the coordinator's decision (b) (Spec Change Log, full-round STOP): the one production change is `TickControlComposition.For` narrowed to the reads it uses, with its callers; no behaviour changes.
- Branch the composition on `supplied` (or anything else) for speed; `supplied` selects only the harness's held controls (D2).

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Route powered | every source on the route's path powered at the committed read | its PowerIn sources pay the drive | none |
| Route opens mid-Run | a source the route depends on reads `Remaining` exactly 0 after tick k | from tick k + 1 the sources behind it are off the drive's paying list and debited nothing for it; the drive's remaining source pays its work | none |
| Unsupplied law Run | `supplied: false` | every source held off: no route closed, no electrical lane paid | none |
| A slot a test requires paid reaches no source | the admitted world | setup precondition fails before tick 1 (D4) | `InvalidOperationException` naming the slot |
| A scene has a contact node whose closure the test does not hold | first composition, before tick 1 | refused (D1) | `InvalidOperationException` naming the contact node |
| A scene has a coordinate-endpoint contact or a latched airflow source, or a held closure names a non-contact node | first composition, before tick 1 | refused (D1, H2) | `InvalidOperationException` naming the node or airflow source |
| A slot a test requires paid does not exist | the admitted world | setup precondition fails before tick 1 (D4, H2) | `InvalidOperationException` naming the slot and the slot count |

</intent-contract>

## Design answers

- **D1 Harness change.** A test-side record `HeldControls(Sources, Contacts)` carries what a test holds: `Sources`, held enables by `ElectricalSourceId` (the device's `RunControlLane.SourceEnable` rows); `Contacts`, a held closure per contact node (what the device's activation network supplies). `HeldControls.None` holds nothing; `HeldControls.EverySourceOff(scene)` and `EverySourceOn(scene)` hold every source `Disabled` or `Enabled`. `SupplyRoutes.Compose(scene, committed, held)`:
  - refuses, before composing, with a setup-precondition `InvalidOperationException` raised by the first composition, before tick 1 (R2; review round 1, item 7), what the law harness cannot compose as the device does: a coordinate-endpoint contact node (the device reads it from the committed actuator position, `FreezeEndpointContacts`); an airflow source with an `Enable` latch (the device reads activation memory); a contact node that `held.Contacts` does not name ("Setup precondition: contact node {id} has no held closure"; every contact node, not only those with a PowerIn edge, so `contactClosed` never needs a value the test did not give); and a held closure naming a node that is not a contact. No law scene needs endpoint or latch reading, so none is implemented;
  - builds controls by calling the device's `TickControlComposition.For(electrical, driveTargets, rows)` itself (N1, as narrowed by decision (b)), with `electrical = PhysicsGpuAbi.ReadElectrical(committed)` and `driveTargets = PhysicsGpuAbi.ReadDriveTargets(committed)`, the device's decoders of the same committed fields, then `controls.Validate(scene.Electrical.Sources.Length, scene.RevoluteDrives.Length)`, as the device does (`WorkshopGpuDevice.cs:134`, with `CompiledSupply`'s counts from `:122`):
    - `rows` are real held run-control rows, one per held source enable: `(new RunControlRow(new RunControlId(i + 1), owner, RunControlLane.SourceEnable, RunControlLanes.Slot(scene, RunControlLane.SourceEnable, owner, id), 0f, 0f, id), RunControlValue.Of(enable))`. A law scene compiles no run-control table, so the harness numbers its held rows' ids in held order (`For` does not read the id);
    - the harness reads no `.Enabled` and builds no `DriveTarget` itself;
  - returns `TickControlComposition.Compose(scene.SupplyGraph, controls, id => held.Contacts[id], electrical, scene.AirflowSources)` unmodified (no latch projection: a latched airflow source is refused above).

  `LawWorld.Inputs(committed, held)` calls it; `Step(ticks, observe, supplied, engine)` composes inside its loop from the world before the tick with `supplied ? HeldControls.None : HeldControls.EverySourceOff(scene)`. `Paying(scene)`, its `PlacedParts.InitialElectrical` use and `Closing` are deleted.
- **D2 Held inputs (coordinator decisions 1 and R1).** Every input the harness supplies is one the device can express; nothing overrides a `Compose` output:
  1. Source enables, per source, as real `RunControlLane.SourceEnable` rows applied by `For` (D1): none when supplied; every source off when unsupplied (U1, ratified); per source in `PrismaticRetentionTests:272` and `DirectionalPrismaticTests`' unsupplied row.
  2. Contact closures, per contact node (the device's activation network): `DirectionalPrismaticTests` holds its two direction contacts per command; any other scene with a contact must hold its closures or is refused (D1). A coordinate-endpoint contact is refused (D1).
  3. No airflow latch memory: an airflow source with an `Enable` latch is refused (D1), so every law-scene airflow source is enabled by its `InitiallyEnabled`, as before.
  4. `PhysicalRequests`, added after `Compose` by the tests that inject them (`PrismaticRetentionTests`), as the device adds `PhysicalRequestComposition` after `Compose`.
  5. `DriveTarget` held with `with`, as the device's held `RevoluteDriveTarget` control replaces the committed target; `Compose` copies `controls.DriveTarget`, so the rule is unchanged.

  Correction (R1): the STOP #3 text said the device takes a directional command from its activation network. It does not: `Compose` derives it (`SupplyRoute.cs:432-438`, `Command`) from the powered state of the drive's positive and negative contact nodes, so the fixture now holds contact closure and lets that rule produce Positive, Negative, Conflict or Hold. Evidence: run log E6, E7.
- **D3 Callers moved.** `LawWorld.Step` and the callers in run log E6's caller table compose per Advance from the world before the tick: `DriveLedgerGrantTests`, `PrismaticRetentionTests` (all six), `RevoluteDriveTests:934`, `:1045`, `RevoluteDriveAdmissionTests:61`, `ReverseTransmissionStateTests:20`, `RowAssemblyTests` (six), `CarriedStateRollbackTests:223`, `TransmissionWindowTests:36`, `DirectionalPrismaticTests` `ControllerFixture.Step`. Overrides Compose now supplies (`TransmissionClosed = [false…]`) are removed. `CarriedStateRollbackTests:223`: an attempt, its retry and the rolled-back stage all compose from the same committed world, the one before the attempt, never from a candidate's output, so the rollback test still stages identical inputs on the retry. Per caller (run log E7):
  - `DirectionalPrismaticTests` `ControllerFixture`: a separate control source (a second battery on the frame, with its source node) is wired to the PowerIn of both direction contacts (100, 101), as a separately wired switch circuit is on the device; the drive's battery (node 104) stays wired to the consumer only. `Step(ticks, command, driveSupplied)` holds closures per command (Positive: 100 closed, 101 open; Negative: the reverse; Conflict: both; Hold: neither) and, when `driveSupplied` is false, holds only the drive's battery off with a per-source held enable; the control source is never held. The `with { PrismaticCommands }` override is deleted. `InactiveCommandsCaptureAndHoldWithoutMotorWork` rows, predicted (run log E8):

    | Row | Composed command | Phase | Defect the row catches |
    | --- | --- | --- | --- |
    | Hold, drive supplied | Hold | Holding | a supplied drive moving or doing work with no command |
    | Conflict, drive supplied | Conflict | Conflict | conflicting direction contacts moving the drive |
    | Positive, drive's battery held off | Positive | Unpowered | a commanded, unsupplied drive running its motor (`ServoCommands.cs:75`, `MotorActive` without `SupplyClosed`) |
    | Negative, drive supplied | Negative | Holding | a drive commanded into the stop it starts at (lower limit 0) driving on |
  - `RevoluteDriveAdmissionTests:61`: its scene has one drive slot, so `Closing(true)` equalled the supplied composition: `Inputs(world.Admitted, HeldControls.None) with { DriveTarget = [target] }`.
  - `PrismaticRetentionTests:418`: slot 0 is the slider, which has no drive and so no route; `Closing(false, true)` equalled the supplied composition: `Inputs(committed, HeldControls.None) with { DriveTarget }`, per Stage from the last committed world.
  - `PrismaticRetentionTests:272`: the gate's drive and the shaft's drive have distinct sources (the shaft's own `scene.Source(shaftSupply)`; the gate's source is now declared in the test, `scene.Consumer(frame, scene.Source(frame), SupplyConsumer.Prismatic(gate))`, with the ratings of the auto-wired source it replaces, 1000 J and 100 W). Held per tick: the gate's source `Disabled` while `tick < 120`; the shaft's source `Disabled` when `release`. Both are source-enable run controls on the device.
  - `PrismaticRetentionTests:77`, `:214`, `:316`, `:836` close no slot: `Inputs(committed, HeldControls.EverySourceOff(scene))`, the unsupplied composition.
  - `RevoluteDriveTests:1045`: the driven rows compose (`HeldControls.None` closed, `EverySourceOff` open); the undriven closed row keeps its hand-built `[[0]]`, an engine-boundary refusal input no graph produces (the refusal under test), not harness composition.
- **D4 The closed-route guard.** "Drive slot … is closed but its route reaches no source" is a setup precondition (`docs/testing-guidance.md#setup-preconditions`), checked once on the admitted world before tick 1 by `LawWorld.RequireClosedRoutes(held, slots…)`, which composes there with `held` and throws if a named slot's paying list is empty; it is never applied per tick, so a legitimate mid-Run drain cannot trip it. Every former `Closing(…, true…)` caller keeps the guard, with `HeldControls.None` and the union of the slots it ever closed: `RevoluteDriveAdmissionTests:61` (slot 0); `PrismaticRetentionTests:418` (slot 1); `PrismaticRetentionTests:272` (slot 1, and slot 2 when `release` is false). Callers that closed no slot (`:77`, `:214`, `:316`, `:836`) need none.
- **D5 The parity rig (run log E5, E6).** A source paying a drive lane reaches exactly 0 only by f32 underflow (E3), so A1 drains a source that pays no drive: it powers a fan and is the condition of a gate on one of the drive's two routes. A fan alone takes it to exactly 0 within a few ticks (law E3 fan-only, k = 6; device E6, k = 3).
- **D6 Device counterpart (coordinator decision 6).** A1d runs A1's topology through the bundle and device path (Battery, Or gate, Motor and Fan parts with a ball in the fan's reach); prototyped in run log E6 (the device opens G1's route after the condition battery reads 0, and B1 is debited exactly 0 from then on). Parity is the same consequences asserted on both.

## Code Map

Owner: this implementation agent (fresh for the slice). Checkout `.claude/worktrees/design-solver-docs`, branch `law-harness-supply-per-tick`, baseline `7fe5f8b4`. Shape: single engine-programme repair (no element). Review tier: **engine, with production code** (decision (b): `TickControlComposition.For` narrowed in `engine/gpu/SupplyRoute.cs`, its callers in `engine/gpu/WorkshopSimulation.cs`; no behaviour change).

### Capability probe

Performed by the implementation owner while planning; each citation re-read in this checkout (run log E2, E6).

| Capability | State | Symbol | Exercising test |
| --- | --- | --- | --- |
| Per-tick composition from a committed read | present | `TickControlComposition.Compose` (`engine/gpu/SupplyRoute.cs:472`), `CompiledSupplyGraph.Resolve` (`:321`, power test `:374`) | `DeclaredPrismaticDriveTests` (composes per tick from committed enables, `:848-850`) |
| Committed electrical read of a world | present | `PhysicsGpuAbi.ReadElectrical` (`engine/gpu/PhysicsGpuAbi.Electrical.cs:58`) | `DriveLedgerGrantTests.ASourcesBalanceFallsByTheDrivesCommittedWorkAndBrakingRefillsNothing` |
| Gate-condition drain on the device | present (prototype, run log E6) | Battery, Or gate, Motor, Fan parts; `WorkshopIntegrationHarness` | `DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings` (topology precedent) |
| Logic gates in law scenes | missing builder: A1 adds `LawScene` builders for a gate node (operation, condition node, PowerIn nodes) and a consumer fed by a node, each resolving nodes by explicit node or source id, with no branching (prototyped in run log E3) | `SupplyNodeKind.LogicGate` | `BothGateTests` (device) |

No open owner decisions; U1 ratified 19 Dec 2026 by coordinator under owner delegation (Spec Change Log).

### Files (owned scope)

- `CuriousContraptions.tests/WorkshopPhysicsLawTests.cs` -- `HeldControls`, `SupplyRoutes.Compose` with its contact refusal, `LawWorld.Inputs`, `RequireClosedRoutes`, `Step`; `Closing` deleted; the `LawScene` gate builders; H1.
- `CuriousContraptions.tests/DriveRequestSplitTests.cs` -- A1 and A1d.
- `CuriousContraptions.tests/RotaryCaptureRowTests.cs` -- `BatteryCapture` steps supplied (its fan needs its source on; run log E6).
- D3's callers: `DriveLedgerGrantTests.cs`, `PrismaticRetentionTests.cs`, `RevoluteDriveTests.cs`, `RevoluteDriveAdmissionTests.cs`, `ReverseTransmissionStateTests.cs`, `RowAssemblyTests.cs`, `CarriedStateRollbackTests.cs`, `TransmissionWindowTests.cs`, `DirectionalPrismaticTests.cs`.
- Decision (b): `engine/gpu/SupplyRoute.cs` (`For`), `engine/gpu/WorkshopSimulation.cs` (its three production callers), and its test callers `ComposedPhysicalSignalTests.cs`, `DeviceDiscardRetryTests.cs`, `EventRingProducerTests.cs`, `RowKernelPerformanceFixtures.cs`, `WorkshopGpuDeviceTests.cs` (and `RevoluteDriveTests.cs:103`).
- Review round 1: `CuriousContraptions.tests/LawScene.Airflow.cs` (`Latch`), the `LawScene.EndpointContact` builder, and the harness refusal Theory beside H1.
- Records: `TODO.md`, `_bmad-output/implementation-artifacts/sprint-status.yaml`, `deferred-work.md`, `docs/planning/invest/vertical-delivery.md`, `docs/planning/invest/engine.md`, `docs/planning/requirements.md` (the LEGACY-0 line), this contract and its run log.

Out of scope, stated: hand-built inputs that resolve no route (`new PhysicsTickInputs(…, SupplyRoutes.Open(…))` or `[]`, for example `AirflowShaftRatingTests`, `CannonIntegrationTests`, `FiniteWork*Tests`, `WorkshopPhysicsLawCylinderTests`) are kernel fixtures with every route open by construction, not the harness; they are unchanged. Engine-input fixtures that hold storage routes or airflow enables by construction, `AirflowSupplyIntegrationTests:28-29` and `:73-75` and `WorkshopPhysicsEngineTests.StepWorld` (`:559-561`), are not the harness either and are unchanged; whether any of them is meant to show device supply behaviour is checked by [`engine-drive-source-settlement`](deferred-work.md#engine-drive-source-settlement) (review round 1, F1).

## Tasks & Acceptance

**Execution:**
- `WorkshopPhysicsLawTests.cs` -- D1, D2, D4 -- one composition per tick.
- D3's callers -- compose per Advance -- no second path.
- `LawScene` -- gate builders -- A1's rig.
- `DriveRequestSplitTests.cs` -- A1, A1d.
- `RotaryCaptureRowTests.cs` -- supplied Run.
- Records -- the coordinator's decisions and the new order.

**Acceptance Criteria:**
- **A1 (parity, law Run).** Given `LawWorld.Step(120, supplied: true)` of a revolute drive (6 rad/s, 20 N·m, rated 20 rad/s) on a 0.6 kg·m² rotor against 15 N·m hinge friction, fed through Or gate G2 (condition: an always-on source C) whose PowerIn takes source B2 (120 W, 1000 J) and the output of Or gate G1, whose PowerIn takes source B1 (120 W, 1000 J) and whose condition is source A (60 W, 2 J), which also powers a 48 W electrical fan (4 N, 12 m/s) blowing on a 1,000 kg receiver; k is the first tick after which A's committed `ElectricalSourceRead.Remaining.Value` is exactly 0 (the field the route rule reads, `SupplyRoute.cs:374`); then:
  - guard: 2 ≤ k ≤ 60 (predicted 6); the upper bound keeps a post-k window of at least 60 ticks, not the prediction;
  - control, ticks 1 to k: B1 and B2 are each debited more than 0 (catches a rig in which B1 never pays, where the positive case below would pass vacuously); tick k is the boundary (B1's route was resolved from tick k − 1's read, A still charged), covered by the control;
  - every tick after k: B1 is debited exactly 0 (an unlisted source has no lane; zero is the contract), and B2 is debited more than 0, the drive's tick work, the per-tick difference of `PhysicsGpuAbi.ReadRevoluteState(world, 0).Work` (as `DriveRequestSplitTests.cs:170`), within 0.1 mJ + 10 %; and the tick work at k + 1 is at least 0.67 mJ (review round 1: a drive that loses all supply after k, B2 and the work both 0, fails here);
  - failure note (the stale list): B1 keeps half the tick work, about 0.04 J at tick 7, the first discriminating tick, and B2 the other half. Tolerance: the gap is 50 % of the work; 0.1 mJ + 10 % stays within half the gap, a quarter of the tick work, whenever the work exceeds 0.67 mJ, which the k + 1 floor asserts (predicted 0.08 J at tick 7 and rising, run log E5; observed 76.7 mJ, run log E14). Floor basis (R5): the tick work is a difference of the cumulative f32 `Work`, whose resolution at A1's tens of joules is about 10⁻⁵ J, so 0.1 mJ is ten times that resolution; the device probe agreed within about 10⁻⁷ J (run log E6).
- **A1d (parity, device Run).** Given A1's topology as placed parts (`PlacedParts.Battery` A 60 J at 0.01 charge and 60 W, B1 and B2 at 120 W, C; two Or gates; a Motor at 6 rad/s, 20 N·m; a Fan supplied by A with a ball in its reach) run 120 ticks through `WorkshopIntegrationHarness`, with k the first tick after which A's committed `Remaining.Value` is exactly 0, then the same guard, control and post-k assertions as A1 hold, with the tick work the per-tick difference of `PhysicsGpuAbi.ReadRevoluteState(committed, i).Work`, i the revolute index of the joint the Motor's drive turns (resolved from the scene's revolutes, not the drive table's index: the Fan's hinge is another revolute; review round 1). Failure note (a device composing once per Run): B1 keeps half the Motor's 2.5 mJ tick work, 1.25 mJ at tick k + 1; the tolerance derivation of A1 holds (2.5 mJ > 0.67 mJ). Predicted k = 3 (run log E6).

## Impact (note, not an acceptance row)

Criterion: no source of any kind reaches `Remaining == 0` in a law Run, and no composed input changes mid-Run, except in A1. Listed with predictions before any run in run log E6: supplied law Runs (17 files) see the same composed fields (no timed transmission, store consumer, directional command or draining source in a LawWorld scene); unsupplied law Runs keep every route open, and the one unsupplied Run with a paid electrical fan, `RotaryCaptureRowTests.BatteryCapture`, steps supplied instead (no drive in its rig; predicted unchanged). In the phase-2 full round any outcome change is a finding with its gameplay reading.

## Element-free answers

Behaviour: the law harness composes each tick's inputs by the production composition on the committed read (Multi-Domain §1). Reusable: `TickControlComposition.Compose`, `PhysicsGpuAbi.ReadElectrical`; no element identity. Declared: A1's rig is law data (generic sources, gates, a revolute drive, an airflow source); the gate builders declare supply nodes and edges only, resolved by id. Execution: committed world → electrical read → `Compose` → tick inputs; Reset restores balances. Owners: the harness owns no new state. Generality: any law scene with any supply graph. Deleted: `SupplyRoutes.Paying(scene)`, `LawWorld.Closing` and its per-slot mask, `DirectionalPrismaticTests`' `PrismaticCommands` override, the once-per-Run inputs in `LawWorld.Step` and every per-Run input built before an Advance loop. Uncertain: none.

## Verification

**Commands:** (executor: implementation owner; raw output under `.tools/law-harness-supply-per-tick-evidence/`)
- Compiler-log builds per `docs/delivery-workflow.md#reproducible-local-verification` -- the five logs present.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root {project-root}` -- PASS, coupling summary and both canaries.
- `git diff --check 7fe5f8b4` -- clean.
- `rg -n "InitialElectrical|SupplyRoutes\.Paying|\.Inputs\(|\.Closing\(" CuriousContraptions.tests` -- hits only single-read route tests with no Advance loop (`PressurePlateTests:596`, `:823`; `StateLatchTests:402-458`; `PoweredGateTests`; `WireConformanceTests:1104`) and per-tick calls inside Advance or Stage loops; no `SupplyRoutes.Paying`.
- Every Advance or Stage loop that closes a drive slot composes inside the loop (read in the diff).
- `rg -nU "with\s*\{[^}]*(PrismaticCommands|DriveSources|TransmissionClosed|AirflowEnabled|StorageRoutes)" CuriousContraptions.tests` -- no hit on a composed input (no post-`Compose` write; R1). Hand-built kernel-fixture inputs (`new PhysicsTickInputs(…) { … }`, out of scope above) use object initialisers, not `with`, and the undriven `[[0]]` refusal row of `RevoluteDriveTests:1045` is hand-built.
- `rg -n "\.Closing\(|SupplyRoutes\.Paying" CuriousContraptions.tests` -- no hit.
- N1: `SupplyRoutes.Compose` builds its controls only through `TickControlComposition.For` followed by `controls.Validate`; in `SupplyRoutes.Compose`, `SourceEnableRow` and `HeldControls`, no `.Enabled` read and no `DriveTarget =` assignment (`SupplyRoutes.Enables`, which reads the authored enables for hand-built kernel-fixture inputs, is the out-of-scope helper named above, not the composition), and `ReadElectrical` and `ReadDriveTargets` appear only as `For`'s two read arguments, decoded from the committed world, with no `WorkshopRead` built (decision (b); read in the diff; `rg -n "\.Enabled|DriveTarget\s*=|ReadDriveTargets|TickControlComposition\.For" CuriousContraptions.tests/WorkshopPhysicsLawTests.cs`).
- H1 (harness precondition check, not an acceptance row): a law scene with a contact node on a route whose closure the test does not hold throws the setup-precondition `InvalidOperationException` naming the node from `LawWorld.Step` before tick 1, with the world still the admitted one; and with the closure held it steps (control).
- H2 (harness precondition checks, not an acceptance row; review round 1 V1 and item 7): `WorkshopPhysicsLawTests.TheLawHarnessRefusesWhatItCannotComposeAsTheDeviceDoes`, one row each, refuses with its named setup-precondition message: a held closure naming a non-contact node; `RequireClosedRoutes` on a slot whose route reaches no source, and on a slot the scene does not have (not an `IndexOutOfRangeException`); a coordinate-endpoint contact and a latched airflow source, from `LawWorld.Step` before its observer runs.
- The full local round with `CSHARP_STATIC_GATE_BINLOGS` and the browser deferral filter, under `caffeinate -i` -- 0 failed, Skipped 0; env log records HEAD and tree.

### Acceptance-to-test table

| Row | Test | Control / boundary | Run |
| --- | --- | --- | --- |
| A1 | `DriveRequestSplitTests.AGateWhoseConditionRunsDryStopsItsSourcePayingTheDriveFromTheNextTick` | control ticks 1 to k (boundary k inside it); guard 2 ≤ k ≤ 60; work floor at k + 1 (shared `AssertConditionDrainParity`) | passed (run log E14, full round 3) |
| A1d | `DriveRequestSplitTests.ADeviceGateWhoseConditionRunsDryStopsItsSourcePayingTheMotorFromTheNextTick` | as A1 | passed (run log E14, full round 3) |
| H1 | `WorkshopPhysicsLawTests.ALawSceneWithAnUnheldContactIsRefusedBeforeTheFirstTick` | held closure closed pays and spins; held open pays nothing and the rotor rests | passed (run log E14, full round 3) |
| H2 | `WorkshopPhysicsLawTests.TheLawHarnessRefusesWhatItCannotComposeAsTheDeviceDoes` | five refusal rows, each before any tick | passed (run log E14, full round 3) |

## Spec Change Log

- **19 December 2026, planning STOP decisions. Decided 19 Dec 2026 by coordinator under owner delegation** (the owner's standing instruction of 19 December: "wherever possible, choose your recommended path so you can execute autonomously without me"; engine design delegated to the coordinator):
  - **O1 (when a source is empty): (i).** A source below 2⁻¹⁸ of its capacity closes no route, offers nothing and reads unavailable, the store payable rule applied to sources. Rationale: a battery stuck at f32 dust and never treated as empty is not play behaviour. Delivered by [`engine-drive-source-settlement`](deferred-work.md#engine-drive-source-settlement) (first planned as its own slice, `engine-source-empty-threshold`; merged by the coordinator, review round 1).
  - **O4 (unmet share): (i).** A lane's unmet share is re-split over the drive's other closed sources by rating. Rationale: a nearly empty high-rated battery stalling a drive beside a full one reads as a bug to a player. Delivered by [`engine-drive-source-settlement`](deferred-work.md#engine-drive-source-settlement) (first planned as `engine-drive-unmet-share-resplit`, after O1's; merged by the coordinator, review round 1).
  - **Scope.** One behaviour per slice; the engine slice tests through the law harness, so this parity fix lands first. The 19 December ruling's (a) and (b) are reassigned by the coordinator under the owner's delegation, nothing dropped: (a)'s drain half and (b), with (a)'s "the other source pays the whole work" and the split-600 stall, to `engine-drive-source-settlement` (first assigned to the two slices it merges). The owner will be told.
  - **O2: accepted.** **O3:** `vertical-delivery.md` lists this slice, the engine work (two slices, merged into `engine-drive-source-settlement` in review round 1) and `basketball-seam-flush`, and places sub-slice E after the catalogue.
- **19 December 2026, planning review (Element-Free Fail `bad_spec`, Blind Hunter). Decided 19 Dec 2026 by coordinator under owner delegation:**
  - **1 Whole composition.** D2 Resolve-only is replaced: the harness composes through `TickControlComposition.Compose`, because freezing `AirflowEnabled` and `TransmissionClosed` while the device recomposes them is a second rule. New D1, D2.
  - **2 Impact.** Re-listed for the widened change with predictions (run log E6); the criterion is any source reaching 0 or any composed input changing mid-Run; an impact note, not an acceptance row.
  - **3 F1, F2 scope.** `DirectionalPrismaticTests` `ControllerFixture.Step`, `PrismaticRetentionTests:418` (and the other five), `CarriedStateRollbackTests:223`, `TransmissionWindowTests:36` and `RowAssemblyTests:176`, `:416` added; the `rg` and loop checks added to Verification.
  - **4 Closing guard.** Once, on the admitted world, as a setup precondition (D4).
  - **5 A1 precision.** k on `Remaining.Value`; guard 2 ≤ k ≤ 60; work from `ReadRevoluteState(…).Work`; failure note at tick 7; tolerance derivation; the control's defect named; tick 1 start; builders by id, no branching.
  - **6 Device counterpart.** A1d added (D6).
  - **7 Records.** The owner's AskUserQuestion answer "E after elements (Recommended)" cited; sub-slice E placed before LEGACY-0 (which closes the coverage and cleanup audits), with `engine.md` and `requirements.md` aligned; "O2 pending" cleared; the Intent cites `#drive-ledger`; the two engine-slice entries amended.
  - **8** No per-tick branching on `supplied`.
  - **U1 ratified 19 Dec 2026 by coordinator under owner delegation** (implementation-owner proposal under decision 1; reason for ratifying: switching every source off is a device-expressible control, so it adds no second rule): `supplied: false` holds every source off (D2), the device-real way to have no route closed; this moves `RotaryCaptureRowTests.BatteryCapture` to a supplied Run (run log E6). Rejected alternatives: U2, the scene's wiring decides (drop `supplied` and admit without auto-wiring), rewrites the meaning of about 320 unsupplied Runs whose drives would then be paid; U3, a harness-only supply switch contact on every route, adds a scene node the device never compiles.

- **19 December 2026, narrow re-review (Element-Free narrow Fail on D2's held overrides). Decided 19 Dec 2026 by coordinator under owner delegation:**
  - **R1 One composition, no override.** `DirectionalPrismaticTests` holds contact closure through the new held contacts, wired so `Compose`'s `Command` rule yields the command; its `PrismaticCommands` override is deleted and D2's claim about the device's activation network corrected. `Closing`'s per-slot mask is replaced by device-expressible configuration: per-source enables (`PrismaticRetentionTests:272`, distinct sources after declaring the gate's source), and the supplied composition where the mask changed nothing (`RevoluteDriveAdmissionTests:61`, one slot; `PrismaticRetentionTests:418`, the other slot has no drive). Every caller was expressible; no STOP. The post-`Compose` write check is added; `DriveTarget` overrides are allowed (D2).
  - **R2 Contact assumption enforced.** `SupplyRoutes.Compose` refuses a scene with an unheld contact node before tick 1 (D1); H1 checks it.
  - **R3** Sub-slice E added to `vertical-delivery.md`'s row-3 line between `catalogue-native-closure` and the LEGACY-0 gate.
  - **R4** U1 ratified.
  - **R5** Quantity basis for the 0.1 mJ floor added to A1.
  - **Attributions.** Sub-slice E before LEGACY-0 is the coordinator's placement inside the owner's "E after elements" order, superseding the coordinator's ruling W1(c) of 8 December 2026 (`spec-docs-autonomy-closure.md:41`, `:194`); credited in deferred-work, sprint-status, `engine.md`, `requirements.md` and `vertical-delivery.md`. The two engine slices ahead of `basketball-seam-flush` (merged into one, `engine-drive-source-settlement`, by the coordinator in review round 1) are the coordinator's decision, not the owner's order, told to the owner in the coordinator's chat update of 19 December 2026; credited in `#test-quality-cleanup`, `#basketball-seam-flush`, TODO.md and sprint-status.

- **19 December 2026, final planning repairs. Decided 19 Dec 2026 by coordinator under owner delegation:**
  - **N1** The harness calls `TickControlComposition.For` itself on a `WorkshopRead` decoded from the committed world, with held source enables as real `SourceEnable` run-control rows, and validates the controls as the device does; its copy of `For`'s projection is deleted (D1). `For` is public and every field it reads can be filled honestly; no STOP.
  - **Blind Hunter (unsupplied row's cause).** `DirectionalPrismaticTests` powers its direction contacts from a separate control source and holds only the drive's battery off in its unsupplied row, so Positive is composed while the drive is unsupplied; each row's command, phase and defect are predicted (D3).
  - **Record.** `#docs-planning-graph-consistency`'s place now reads after sub-slices B–D and before EL-223 (coordinator decision O2), with E after the catalogue.
- **19 December 2026, phase 2 deviation (implementation owner; awaiting the coordinator's ratification).** A held source enable is committed: `For` starts from the committed enable (`engine/gpu/SupplyRoute.cs:460-466`) and the engine writes the tick's enable into the world (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs:66-67`), as the device's source-enable control persists until set again (run log E10). D1 and D3 assumed a source held off for some ticks would be on again once no longer held. Changes beyond D1 and D3, test staging only, within D2 item 1 (source-enable rows):
  - `HeldControls.EverySourceOn(scene)` added beside `EverySourceOff`;
  - `PrismaticRetentionTests:272` holds both enables every tick, Enabled as well as Disabled (gate off before tick 120 and on from then; shaft off when releasing, on otherwise);
  - `PrismaticRetentionTests:316` adds one tick holding every source on before its paid follow-on charge.
  - No assertion or bound changed; no product change. Every `supplied: false` Step now commits every source Disabled from tick 1; any outcome change that causes in the full round is an A2 finding.
  - **Ratified 19 Dec 2026 by the coordinator under owner delegation:** held enables are committed and persist, as on the device, through `HeldControls.EverySourceOn` and the re-staged `PrismaticRetentionTests` `:272` and `:316`.
- **19 December 2026, full-round STOP (run log E11). Decided 19 Dec 2026 by the coordinator under owner delegation for engine design: option (b).** `TickControlComposition.For` is narrowed in production to take only what it reads: `For(PhysicsElectricalRead electrical, PhysicsDriveTargetRead driveTargets, held)`. Rationale (coordinator): a function that demands four fields it never reads forces callers to fabricate or over-validate; narrowing keeps one path and removes the refusal class without touching the 35 envelope tests. Consequences:
  - The slice is now engine tier with production code: `engine/gpu/SupplyRoute.cs` (`For`) and its three production callers in `engine/gpu/WorkshopSimulation.cs` (the tick's Advance and `ValidateAppliedControls`), which pass the committed `WorkshopRead`'s `Electrical` and `DriveTargets`. Every test caller is updated (`DeviceDiscardRetryTests`, `EventRingProducerTests` ×2, `WorkshopGpuDeviceTests`, `ComposedPhysicalSignalTests` ×2, `RevoluteDriveTests:103`, `RowKernelPerformanceFixtures`); no overload or old signature remains.
  - N1 now reads: the harness calls the same `For` with `PhysicsGpuAbi.ReadElectrical(committed)` and `PhysicsGpuAbi.ReadDriveTargets(committed)`; no `WorkshopRead` is built in the harness and the `ReadDynamicBodies` and `ReadPhysicalRevision` calls are deleted. Nothing is invented.

## Review Triage Log

- **19 December 2026, review round 1 on `6bf7e4d1` (Blind Hunter, Edge Case Hunter, informed review; triaged by the coordinator, every confirmed finding graded high and fixed in one batch; fixes in run log E14):**
  1. **Drain parity hole (tests).** `AssertConditionDrainParity` passed a drive that lost all supply after k (B2 0, work 0). Fixed: every post-k tick asserts B2 debited more than 0, and tick k + 1's work is at least 0.67 mJ, the floor at which 0.1 mJ + 10 % stays within half the gap, a quarter of the tick work (observed A1 76.7 mJ, A1d 2.5 mJ, both above). The redundant tick-k boundary assertion is deleted (the control covers k); the comment's wording corrected.
  2. **A1d revolute index (tests).** `ReadRevoluteState` was given a drive-table index; it now gets the revolute index of the joint the Motor's drive turns (the Fan's hinge is another revolute). Same observed work: the two indices coincided in this scene.
  3. **`ControllerFixture.Step` (tests).** `driveSupplied: true` now holds the drive's battery `Enabled` explicitly; the doc comment says a held enable persists.
  4. **`RevoluteDriveTests` driven row (tests).** `RequireClosedRoutes(HeldControls.None, 0)` added as its setup precondition.
  5. **V1 negatives (tests).** H2 refuses a held closure naming a non-contact node, a closed slot that reaches no source and an out-of-range slot (`RequireClosedRoutes` now names the missing slot instead of an index fault).
  6. **F2 (harness).** `SourceEnableRow`'s unreachable `Resolves`/`BoundsAdmitted` refusal deleted.
  7. **Latent composition gaps (harness).** `SupplyRoutes.Compose` refuses a coordinate-endpoint contact and a latched airflow source with typed setup-precondition messages (H2 rows); no endpoint or latch reading implemented; the latch projection `_ => false` removed; doc comment and D1 state the refusals.
  8. **I1 (records).** The Never annotated with decision (b); D1 rewritten to the narrowed `For`; N1 rewritten; the Code Map tier is engine with production code; the decision (b) files added to the owned scope.
  9. **V2 (records).** The acceptance table cites run log E14 and full round 3.
  10. **F1 (records).** The out-of-scope line names the engine-input fixtures that hold storage routes and airflow enables; a check is added to `engine-drive-source-settlement`.
  11. **Records.** The verification `rg` commands and their output are in run log E14.
  - **Coordinator decision, 19 December 2026, under owner delegation:** `engine-source-empty-threshold` and `engine-drive-unmet-share-resplit` merge into one engine slice, `engine-drive-source-settlement` (one rule, Multi-Domain §1 drive sources; their acceptance Runs share a rig). TODO.md, sprint-status, deferred-work, `vertical-delivery.md` and this contract's O1/O4 links updated.

## Publication receipt — 19 December 2026

- SnapshotApproval: independent Pass on `504522050a434c9222c7fed23a23753f64a90c85` (the coordinator, after both reviewers' narrow rechecks and the final diff scope check), conditional on the maintainability gate on the clean tree, which passed.
- Maintainability gate on the clean tree at `50452205` (`.tools/law-harness-supply-per-tick-evidence/full-round-3/maintainability.log`): "PASS canary reported for every metric; test-project canary not reported"; "PASS coupling canary reported every strength and rule; controls clean; test project excluded"; "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0"; gate "violations=0 (metrics=0, coupling=0). PASS".
- `git ls-remote origin refs/heads/main` before the push returned `7fe5f8b459775981c4781c0116397307a6a40e53`; `git push origin 50452205…:refs/heads/main` fast-forwarded `7fe5f8b4..50452205`; `git ls-remote origin refs/heads/main` then returned `504522050a434c9222c7fed23a23753f64a90c85`.
- Full round 3 (run log E14): 8,296/374/332/131/17 = 9,150 passed, 0 failed, `Skipped: 0`; 0 warnings. Hook 151/151.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October). Browser qualification stays pending until the post-catalogue E2E phase.

## Auto Run Result

Status: done. Published `50452205` to `origin/main` on 19 December 2026 (Publication receipt above). Planning approved 19 December 2026 by the coordinator (Element-Free Scoped Pass on N1, D1 and D2 item 1; Blind Hunter closed with no new findings). Phase 2 implemented: candidate awaiting independent review. One prediction missed (run log E10): a held source enable is committed, as the device's source-enable control is, so two `PrismaticRetentionTests` Runs that switched a source off and later relied on it being on now hold it on explicitly (`HeldControls.EverySourceOn` added beside `EverySourceOff`); no product change. STOP at the full round (run log E11): 35 engine-law Runs that stage worlds outside the device read's admitted envelope were refused by the `ReadDynamicBodies` decode N1 required for `WorkshopRead.Bodies`. Resolved by the coordinator's decision (b) (Spec Change Log): `TickControlComposition.For` narrowed in production to the electrical and drive-target reads; the persistence deviation ratified. Full round 2 (run log E13): 9,145 tests, 0 failed, Skipped 0; candidate committed as `6bf7e4d1`. Review round 1 (Review Triage Log): every finding fixed in one batch and the candidate amended (one commit on `7fe5f8b4`); full round 3 (run log E14): 9,150 tests (CuriousContraptions.tests 8,296, with H2's five rows), 0 failed, Skipped 0, as predicted; SnapshotApproval Pass on `50452205`, published (run log E15).

---
title: 'A supply source paid by shaft work (ENGINE-SUPPLY-SHAFT-SOURCE)'
type: 'feature'
created: '2026-12-24'
status: 'done'
baseline_revision: '7a349f880c47151e80a1722cb07dfa72a787d3fd (origin/main)'
review_loop_iteration: 1
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
deferred: []
---

<a id="shaft-source-planning-record"></a>
## Planning record

- **Planned 24 December 2026** by the implementer launched by the coordinator in worktree `lane-supply-shaft`, branch `engine-supply-shaft-source`, at origin/main `7a349f88`. Source: [epics.md, Story ENGINE-SUPPLY-SHAFT-SOURCE](../planning-artifacts/epics.md#story-engine-supply-shaft-source-a-supply-source-paid-by-shaft-work); design inputs carried from [the sibling contract](spec-engine-supply-drive-demand.md) D9, SD9 and its third re-audit's F1 and F2 ([run log E5–E7](run-logs/spec-engine-supply-drive-demand.md#e7-third-re-audit-split)). Run log: [spec-engine-supply-shaft-source.md](run-logs/spec-engine-supply-shaft-source.md).
- **Decisions** are in the Code Map. Each reads "Decided 24 Dec 2026 by the implementer under coordinator delegation" (owner delegation of engine design, 3 December 2026; game intent: a generator lights its loads only while its shaft turns, every joule it delivers was taken from that shaft, and nothing is stored for later).
- **Departure (process).** The story and its sprint row require an independent planning audit before implementation. The coordinator's dispatch of 24 December 2026 orders this story planned and implemented straight through with no planning-STOP round; the independent reviews of the code candidate stand in for it. Recorded here and in the handback, not silently skipped.
- **Repair ruling, 24 December 2026** (decided by the coordinator under owner delegation, after both reviews of `f69f1cc3` failed): *collect first, then deliver* replaces "deliver, then brake for what was owed", which paid for work its shaft never did (run log E4). It amends the "no stored credit" clause: see **Never**. S2–S4 state the law; the departures from the story's design inputs are the first-tick supply, SS5's reference point, the process departure above, the undeclared `Port` (S1) and this ruling.
- **Owner items:** none. No scope cut or gate waiver.
- **Published** 24 December 2026 at `deee7d62` (code `14ae8d13`) after SnapshotApproval by the informed reviewer; the blind re-review also passed (run log E6).

<intent-contract>

## Intent

**Problem:** a supply source can pay only from its own store or without limit (ENGINE-SUPPLY-DEMAND D4). No source converts shaft work into supply, so EL-233 (Generator) cannot be declared, and a battery charged by a crank, the card's disqualifier, is the only stand-in.

**Approach:** add a third payment kind, `Shaft`, to the one source payment table. The source collects work from its shaft through one resisting row on the declared coordinate, at most one tick of its rating, and offers in each tick what it has collected. The airflow shaft row is generalised in place into that one coordinate-paid row family.

## Boundaries & Constraints

**Always:**
- The drive ledger, source reservation, unmet-share rounds and charge rule stay ENGINE-ROW-KERNEL's and ENGINE-SUPPLY-DEMAND's; this slice only adds where one source's offer comes from and what its debits cost its shaft.
- The grant is the offer at L2T, a tick's energy at every cadence (power × dt), like every other grant.
- Closed sets are enums routed by tables (`ElectricalSourcePayment`, `RowSourceTable`); undefined raw values are refused at each decode.
- Tests run the real compiled simulation through `LawScene` and assert relations with literal oracles; each tolerance names the defect it excludes.

**Never:**
- A store, a battery or an energy credit for the loads, beyond the one-tick transfer buffer E of S2: E ≤ P·dt (0.5 J at 60 W and 120 Hz) is what the shaft has paid for and the loads have not yet drawn, it is never a store a load can run on after the shaft stops, and it is 0 on Run and Reset; a second row family or brake law; a per-element branch; a fallback for old source rows.
- Hashes, byte identity, copied production constants or skipped tests.

## I/O & Edge-Case Matrix

| Input | Outcome |
| --- | --- |
| Shaft turning above cut-in, E below P·dt | One row brakes the shaft by at most min(τ_max·h, room ÷ η ÷ \|ω\|), never below cut-in; E rises by η times the work the row took |
| E above 0 at a tick's start, source enabled | Offer E, at most P·dt; powered; what the loads draw leaves E |
| Shaft below cut-in at a tick's end, or a Run's first tick | E is 0, drawn or not: nothing offered, unpowered |
| A motor too weak to turn the shaft against the brake | The shaft is held at cut-in and the source supplies η times the motor's work, steadily |
| No load, or a holding drive within its allowance | E stays full, no row, the shaft keeps its speed |
| Charge binding on a shaft source | Refused at bundle validation (`Presentation.Charge`) |
| Shaft parameters out of domain, or a coordinate the owner does not own | Refused at bundle validation or admission |
| Undefined payment kind on the wire or in the ABI | Refused at decode |

</intent-contract>

## Code Map

Symbols at `7a349f88`.

### Capability probe

- **Present:** the payment table `ElectricalSourcePayments` (`ElectricalSourceValues.cs`), read by the offer (`WorkshopPhysicsEngine.Supply.Offer`), the payment (`EnergyAccounting.SourcePayment`), the committed read (`ElectricalSourceRead.Charged`), the candidate checks (`PhysicsReadValidation`) and bundle validation (`SupplyBundleValidation.HoldsBalance`). The shaft-paid airflow row: `CouplingRowAssembly.ShaftPaidRow`, `RowFamily.ShaftPaidAirflowRow`, `RowAssembler` over `ShaftInput`, `RecordShaftAllowances` (L8).
- **Missing (delivered here):** a source paid by shaft work: its declaration, its offer, its brake and its committed state. EL-233 row 64.
- **Direct consumers that change:** `SupplySourcePayment` JSON polymorphism; `WorkshopPhysicsCompiler.ElectricalSourceFor`; `PhysicsDeclarations` source admission; `PhysicsGpuAbi.Electrical` (row layout); `schemas/workshop_wire.fbs` and the generated C# and TS; `WorkshopWireFlatBuffers` (read) and `.Compiled` (declaration); `PhysicsReadValidation`; `SupplyBundleValidation`; `RowKinds`; LawScene.

### Files (owned scope)

- `CuriousContraptions.Abstractions/SupplyContractValues.cs`: `SupplySourceShaftDescriptor(Coordinate, PowerLimit, MaxTorque, CutInSpeed, Efficiency, Enable)`.
- `CuriousContraptions.Abstractions/ElectricalSourceValues.cs`: `ElectricalSourcePayment.Shaft`; the route table's offer column; `ElectricalShaftPayment` on `ElectricalSourceDeclaration`, validated per kind.
- `CuriousContraptions.Abstractions/PhysicsElectricalRead.cs`: `ElectricalSourceRead` carries the collected work, `ShaftCollected`; `Charged` reads the route.
- `engine/gpu/PhysicsGpuAbi.Electrical.cs`: the source row grows to 80 bytes; shaft declaration inside the declaration bytes; collected work in the state.
- `engine/gpu/WorkshopPhysicsCompiler.cs`, `engine/gpu/PhysicsDeclarations.cs`, `engine/gpu/PhysicsReadValidation.cs`, `engine/gpu/WorkshopWireFlatBuffers.cs`, `engine/gpu/WorkshopWireFlatBuffers.Compiled.cs`, `schemas/workshop_wire.fbs`, `tools/e2e/workshop-wire.ts` if its mocks need the new fields.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs` (the offer), `.EnergyAccounting.cs` (payment from the collected work), `.RowLedger.cs` (lane draws), `.RowAirflow.cs` (allowances filtered by table), `.RowCapture.cs` (the shaft sources' rows join L2S, collection ends L8), new `.ShaftSupply.cs`; `Rows/CouplingRowAssembly.cs`, `Rows/RowAssembler.cs`, `Rows/RowKinds.cs`.
- `CuriousContraptions.Bundle/SupplyBundleValidation.cs`; `CuriousContraptions.Bundle/RunControlBindings.cs` (a shaft source's ratings are not run-controlled).
- Tests: new `CuriousContraptions.tests/ShaftSupplyTests.cs` and `ShaftSupplyTests.Energy.cs`; LawScene `ShaftSource`; wire, read and bundle tests where they enumerate payment kinds.
- Docs: `docs/design/multi-domain-simulation.md` §1, §2, §4; `docs/design/physics-core-and-soa.md` (§5.5 row table, box rows, canonical row order); `docs/design/architecture-and-isolation.md` (L2S row, acyclicity); `docs/planning/elements/EL-233-generator.md` row 64; records.

### Decisions

- **S1 Payment kind.** Decided 24 Dec 2026 by the implementer under coordinator delegation. `ElectricalSourcePayment.Shaft = 2` joins {Store, Unlimited} in C#, the schema enum and the ABI. `SupplySourceShaftDescriptor(Coordinate, PowerLimit, MaxTorque, CutInSpeed, Efficiency, Enable)` names one of the package's revolute coordinates and five of its parameters. The story's `Port` is not added: unlike the airflow coordinate input, whose port decides whether a jet is connected, a generator converts whatever turns its own coordinate, so a port field would gate nothing and be read by nothing (the sibling's D6 deleted such fields).
- **S2 The law: collect, then deliver.** Decided 24 Dec 2026 by the coordinator under owner delegation (the repair ruling; it replaces the implementer's law of the same day). A shaft source holds no balance and commits one value, its *collected work* E, 0 ≤ E ≤ P·dt, 0 at admission. (1) A tick offers E; what the loads draw leaves E, and a payment is never more than E. (2) In every substep of the same tick a source with room in E emits one shaft-paid row (S4), which brakes the shaft by at most τ_max and at most the work that fills the room, room ÷ η. (3) At L8, after the substep's payments, E' = min(P·dt, E + η·a), a = max(0, −λ·J·v_after) the work the row took. (4) The row's target is the cut-in speed in the direction of spin, so it never pulls the shaft below cut-in, and a shaft below it is not braked. (5) A full source emits no row. *Energy:* a is the measure L8 charges every drive by, so over any set of rows on a shaft Σ λ·J·v_after is at least the kinetic energy gained: collected work is at most η times the drives' paid work plus the energy the shaft lost, for a weak motor, a geared shaft, two sources or a jet beside a source.
  - *Room counts the lanes' next draw* (refinement by the implementer, 24 Dec 2026, on measurement): a drive draws at L8, after the row was sized, so the room is P·dt − E plus what the source's lanes drew in the tick's previous substep; E stays clamped at P·dt. Without it E ended every tick one substep's draw short, and a drive needing 54 W of 60 W got 35, 22 and 12 W at 60, 120 and 240 Hz where a 60 W mains holds it at speed (run log E4). It is scratch within a tick, never committed. Cost: when a drive stops drawing, at most one substep's draw is taken from the shaft and not kept.
  - *A stopped shaft drops E* (refinement by the implementer, 24 Dec 2026, on a failing test): at the tick's end a source whose shaft is below cut-in by more than ε_v commits E = 0, by the test that ends its brake row. Without it a stopped generator with nothing connected keeps a full E and reads powered for the rest of the Run.
  - *Rounding is not collected* (refinement by the implementer, 24 Dec 2026, on measurement): point 4 alone left a heavy shaft coasting at cut-in switching its supply up to 540 times in 4 s, because the solve holds the shaft at its target with impulses of a few f32 steps. So a row below its bound, one that holds the shaft at cut-in, collects nothing when its work fails the existing [payable test](../../docs/design/multi-domain-simulation.md#contact-work) (2⁻¹⁸) against twice the shaft's kinetic energy; a row at its bound collects all it took. The same test against P·dt commits a residue its consumers left as 0 at the tick's end ([empty source](../../docs/design/multi-domain-simulation.md#empty-source)). No new threshold and no timer. Cost: a drive that would speed the shaft up by less than 2⁻¹⁸ of its speed in a substep (0.0018 rad/s² at 1 rad/s) supplies nothing.
  - *The three refinements above were accepted* on 24 December 2026 by the coordinator under owner delegation.
  - *Accepted behaviour* (the blind re-review's two observations, neither rated a defect; ruled by the coordinator, 24 December 2026: both only lose energy and need setups far outside shipped parts): a very heavy shaft at cut-in with a very weak motor supplies nothing, for example 10 kg·m² at 10 rad/s with 0.1 N·m; and supply toggled every tick wastes shaft work, 0.62 of the shaft's loss delivered at 240 Hz against 0.80 for steady demand.
- **S3 One committed value.** Decided 24 Dec 2026 by the implementer under coordinator delegation; the value is the ruling's. The main thread's route closure (`ElectricalSourceRead.Charged`) and the engine's L2T offer read E through the payment table, so powered ⇔ E > 0 by construction (F2). E is 0 at admission, so a Run's first tick offers nothing and a source is powered from the tick after its shaft first turns above cut-in. E lives in the world row, so a discarded tick rolls it back.
- **S4 One coordinate-paid row.** Decided 24 Dec 2026 by the implementer under coordinator delegation. `RowFamily.ShaftPaidAirflowRow` becomes `RowFamily.ShaftPaidRow`; `CouplingRowAssembly.ShaftPaidRow` takes its source table, a substep energy and a floor speed ω_f, with bound min(τ_max·h, energy ÷ max(|ω|, ω_f)) and target ω_f in the direction of spin. A jet passes P_shaft·h and floor 0 (its row unchanged); a supply source passes room ÷ η and its cut-in speed, and its row acts only against the spin. A shaft slower than its floor by more than the kernel residual ε_v gets no row, so a resting shaft can sleep. `RowSourceTable.ElectricalSources` follows `AirflowSources` in the canonical table order. L8 records jet allowances only from `AirflowSources` rows and collected work only from `ElectricalSources` rows. *Jets do not share the repaired defect:* a jet spends only what its row absorbed in the previous substep and nothing in a Run's first, so it never delivers before its shaft has paid (SS19).
- **S5 Domains.** Decided 24 Dec 2026 by the implementer under coordinator delegation. Bundle: the five parameters are distinct; power limit Real W > 0; maximum torque Real N·m > 0; cut-in speed Real rad/s > 0 with a maximum of at most the 128 rad/s spin clamp (`Shaft.CutInSpeed`); efficiency Real None with range in (0, 1]; the coordinate is a revolute of the package. Admission: the same domains in f32 (cut-in at most the spin clamp, 128 rad/s), and the coordinate is an admitted revolute whose body B the source's owner owns. A Store or Unlimited source carries no shaft payment and a Shaft source carries no capacity or initial charge.
- **S6 Presentation.** Decided 24 Dec 2026 by the implementer under coordinator delegation. A shaft source holds no balance, so the existing D12 rule refuses a charge binding on it; `CommittedSupply` reads `Available`.

### Overlap

Lanes ENGINE-CAPABILITY-INSTANCES C2/C3 and ENGINE-STATE-DELTAS run in parallel. Shared files: `schemas/workshop_wire.fbs` and generated code, `PhysicsGpuAbi*`, `WorkshopPhysicsEngine.RowCapture.cs`, tracking docs. This slice avoids `WorkshopPhysicsEngine.Compliant.cs`, `PhysicsInteractionSnapshot`, `SceneGeometry`, `SnapSockets`, the socket rules of `BundleValidator`, `Rows/StateDeltaChannel.cs`, `MassChange.cs` and the mass lanes of `PhysicsGpuAbi.ValidateBodyDeclarations`.

## Tasks & Acceptance

One group: S1–S6, then acceptance, docs, the full round and records.

**Acceptance** (story rows (a)–(f) as SS1–SS6; story parameters η 0.8, τ_max 10 N·m, cut-in 1 rad/s, 60 W unless stated; frictionless hinges; 120 Hz unless stated; oracles in run log E1):
- **SS1 (a)** flywheel 1 kg·m² at 20 rad/s charging an empty 100 J store at 100 W, 1 s: gain ÷ flywheel loss in [0.72, 0.89] (defects: no η, 1.0; η twice, 0.64; band at half of each gap from 0.80); gain ≤ 0.8 × loss, with 0.1 % for solver rounding: nothing is delivered before the shaft has paid for it (defect: no η, gain − 0.8·loss ≈ 12 J).
- **SS2 (b)** below rated: 100 kg·m² at 6 rad/s, and at −6 rad/s, a 30 W standing draw, 1 s: 30 J ± 2 % delivered (start-up tick and offer 48 W ≥ 30 W) and flywheel loss 37.5 J ± 2 % (defects in the brake: no η, 30 J; η twice, 46.9 J).
- **SS3 (c)** cut-in: 1000 kg·m² at 0.95 rad/s: no delivery to a 5 W draw and the source reads unavailable on every tick; at 1.05 rad/s it reads available from the first tick's commit and delivers 5 J ± 2 % in 1 s, the first tick unsupplied; neither is available as admitted (defect: a cut-in ignored, or applied to the wrong side).
- **SS4 (d)** a shaft spun into a travel stop and held there: from the first tick that commits it below cut-in the store it charges gains nothing and the source reads unavailable, also with nothing connected; before that it gained (defect: a crank battery, charging after the shaft stopped).
- **SS5 (e)** no load: a 20 rad/s 1 kg·m² flywheel keeps its speed exactly-to-rounding (≥ 99 %) for 2 s with nothing debited; a holding drive on the source keeps its 1 kg load within the 0.5 mm Joint Rest Error of where it caught it, from 0.25 s to 2 s, and the flywheel keeps ≥ 99 % of 20 rad/s (defect: braking by grant, about 50 %). **Departure from story row (e)** (Decided 24 Dec 2026 by the implementer under coordinator delegation): the story measures the 0.5 mm from the authored start. S3 leaves a Run's first tick unsupplied, so the load falls freely for that tick and is caught 0.67 mm down, and Constraints §2's arrival rule leaves a drive that starts arrived there until its error passes 1 mm. The row therefore bounds the hold from the catch at 0.5 mm and the whole fall at 1 mm.
- **SS6 (f)** the brake's torque limit caps a slow shaft: a 1000 kg·m² flywheel at 5 rad/s charging at 100 W for 1 s gives 40 J ± 2 % (10 N·m × 5 rad/s × 0.8) and at 10 rad/s the rating, 60 J ± 2 % (defect: a supply its brake did not earn, 60 J at both). It replaces the carried-remainder row: no remainder exists, and its 0.06 J bound was the former law run again outside the engine. A decelerating shaft's energy limit is SS16's.
- **SS7 (F1 cadence)** a 100 kg·m² flywheel at 20 rad/s charging a 1000 J store at 100 W for 1 s at 60, 120 and 240 Hz: delivered ≥ P·(1 − 1/F)·(1 − 0.01), the closed-form floor of a saturated offer less the start-up tick, and ≤ P·1 s (defects: F1's 0.89, 0.80, 0.67 of P·t), and the three agree within 2 %.
- **SS8 (lane debits)** a moving revolute drive (5 N·m, rated 4 rad/s, target 2 rad/s, a 1 N·m friction hinge) paid by the source on a 10 kg·m² 20 rad/s flywheel for 1 s: the source's summed committed debit is positive and the flywheel loss is that debit and the work still held, ÷ 0.8 ± 5 % (defects: no brake for L8 lane debits, only the first fill lost; no η, loss = the two).
- **SS9 (refusals)** at admission: a shaft source with η 0 or 1.5, τ_max 0, cut-in 0 or above the spin clamp, or a coordinate its owner does not own; a Store source carrying a shaft payment; a Shaft source without one or carrying capacity. At bundle validation: a shaft source's out-of-domain or repeated parameters, a non-revolute or missing coordinate, and a charge binding on it; its four ratings count as bound outside the run-control lanes, its enable as the source-enable lane. At decode: an undefined payment kind in the ABI row and on the wire, and a shaft row naming no revolute, with η above 1 or relabelled Unlimited.
- **SS10 (wire)** a shaft source's declaration and committed read round-trip through the wire with every field.
- **SS11 (airflow unchanged)** the airflow shaft tests (`ShaftPaidJetAllowanceTests`, `AirflowShaftRatingTests`, `AirflowSupplyIntegrationTests`, `AirflowRuntimeTests`) pass unchanged; in a scene with both a shaft-paid jet and a shaft source each shaft loses within 2 % of what it loses with the other idle (defect: one table's absorbed work credited to the other).
- **SS12 (package on the device)** a package declaring a shaft source, turned by a Battery-fed Motor through a mechanical link, supplies a second Motor to its 6 rad/s ± 2 % while its shaft turns; with the Battery switched off it reads unavailable, leaves that Motor unsupplied and pays nothing; Reset returns it to no collected work and the machine runs again. Every tick passes the device's candidate and read checks.
- **SS13 (discard)** with every tenth tick discarded and advanced again, the flywheel loses what it loses without, within 0.05 J (defect: a discarded tick billed again, 7.5 J).
- **SS14 (weak motor)** at 60, 120 and 240 Hz, mains motors of 0.1, 1, 2 and 5 N·m on the source's own shaft: the store gains ≤ 0.8 × the motor's paid work, and once on the supply stays on, within 5 % tick to tick (defects: gain 1.1 to 12 times the work; a supply switching tick by tick). Control: 20 N·m holds 6 rad/s and supplies the most.
- **SS15 (no perpetual motion)** at each rate, a 5 J store runs a 1 N·m motor on the shaft of the generator that charges it, 0.05 N·m of friction: the store falls in every 5 s and the machine has stopped by 30 s (defect: 5 J grew to 100 J). Control: on the mains the shaft still turns.
- **SS16 (lone flywheel)** at each rate, 0.001 to 10 kg·m² at 2 to 20 rad/s, in both directions: gain ≤ 0.8 × loss, the shaft is left at cut-in ± 1 %, and the supply goes on once and off once (defects: 0.33 J from 0.125 J; 130 switches while 10 kg·m² coasts). Control: 1 and 10 kg·m² give at least 0.98 of 0.8 × loss.
- **SS17 (drive near the rating)** at each rate, a drive needing 54 W of the 60 W holds 6 rad/s ± 2 %, as on a 60 W mains (defect: 4.0, 2.5 and 1.3 rad/s).
- **SS18 (two sources, one shaft)** at each rate: together ≤ 0.8 × loss, each above 0. Control: one alone gives more than either beside the other.
- **SS19 (jet and source, one shaft)** at each rate: the store's gain ÷ 0.8 plus the kinetic energy the jet gave a plate ≤ the shaft's loss. Controls: each alone.
- **SS20 (sleep)** a generator shaft that comes to rest sleeps, supplies nothing, and supplies as before when driven again. Control: it never sleeps while driven.
- **SS21 (committed checks)** a debit above the collected work, more collected than P·dt, and collected work on a source no shaft pays are each refused, beside the same read admitted.
- **SS22 (save; `ShaftSupplyTests.ASavedMachineWithAShaftSourceLoadsAndSupplies`, which carries no SS label)** the SS12 machine saved and loaded equals the authored one and its generator supplies the second Motor to 6 rad/s ± 2 %.

## Spec Change Log

1. 24 December 2026: created at `7a349f88` (run log E1).
2. 24 December 2026, replacement implementer: SS3's availability tick stated exactly; SS5 measured from the catch (departure recorded in the row); SS9 names its decode and run-control cases; SS11's shared-scene case, SS12 and SS13 added; `RunControlBindings.cs` joins the owned files (run log E2).
3. 24 December 2026, repair round 1 (run log E4): the repair ruling's law in S2–S4 and the **Never** clause; SS1, SS4, SS6, SS8 and SS12 restated for it; SS14–SS22 added; a reverse-spin case in SS2; the cut-in range refused at bundle validation (S5).
4. 24 December 2026, published (run log E6): the three refinements' acceptance and the two accepted behaviours recorded in S2; SS22's row names its test.

## Design Notes

**Element-free answers.** *Behaviour:* a payment kind and a row family, no element named. *Reusable:* any package declares a shaft source as data. *Declared:* coordinate and parameters. *Execution:* L2T offer from committed state; L2S/L4 row; L8 payment, then collection. *Ownership:* the payment table owns the offer; the row assembly owns the brake. *Generality:* one row law for jets and sources. *Deleted:* `RowFamily.ShaftPaidAirflowRow`. *Uncertain:* none.

**Deletes:** `RowFamily.ShaftPaidAirflowRow` (renamed in place), the 64-byte source row layout.

## Verification

- Incremental `dotnet build CuriousContraptions.tests`, scoped `dotnet test --no-build --no-restore --filter FullyQualifiedName~ShaftSupplyTests`.
- One full round on the committed candidate into `.tools/ss/round-r2/` (env, five builds with 0 warnings, every test project 0 failed 0 skipped, registration filter, maintainability, diff-check, e2e `tsc --noEmit`).

### Acceptance-to-test table

| Row | Test |
| --- | --- |
| SS1 | `ShaftSupplyTests.AFlywheelChargingAStorePaysForEachJouleWithItsShaftWork` |
| SS2 | `ShaftSupplyTests.ABelowRatedDrawBrakesTheShaftByItsPowerOverEfficiency` |
| SS3 | `ShaftSupplyTests.AShaftBelowCutInSuppliesNothingAndAboveItSuppliesItsDraw` |
| SS4 | `ShaftSupplyTests.AShaftStoppedByATravelStopStopsSupplying` |
| SS5 | `ShaftSupplyTests.WithNoDebitTheShaftKeepsItsSpeed` |
| SS6 | `ShaftSupplyTests.ASlowShaftSuppliesWhatItsBrakeTorqueCanTake` |
| SS7 | `ShaftSupplyTests.SaturatedDeliveryIsThePowerLimitAtEveryCadence` |
| SS8 | `ShaftSupplyTests.AMovingDrivesDebitsBrakeTheShaft` |
| SS9 | `ShaftSupplyTests.OutOfDomainShaftSourcesAreRefusedAtAdmission`, `ShaftSupplyTests.AnInconsistentShaftRowIsRefusedAtDecode`; `SupplyDemandTests.AnUndefinedPaymentKindOrAnUnlimitedSourceWithAStoreIsRefused` (undefined kind); `BundleValidatorTests.AShaftSourceNamesFiveTypedParametersAndOneOfItsHinges` |
| SS10 | `ShaftSupplyTests.AShaftSourceRoundTripsThroughTheWire` |
| SS11 | the named airflow classes, unchanged; `ShaftSupplyTests.AShaftPaidJetAndAShaftSourceEachBrakeTheirOwnShaft` |
| SS12 | `ShaftSupplyTests.ADeclaredGeneratorSuppliesAMotorOnlyWhileItsShaftIsTurned` |
| SS13 | `ShaftSupplyTests.ADiscardedTickIsPaidOnce` |
| SS14 | `ShaftSupplyTests.AWeakMotorGivesASteadySupplyWithinTheWorkItIsPaid` |
| SS15 | `ShaftSupplyTests.AStoreFeedingItsOwnGeneratorRunsDown` |
| SS16 | `ShaftSupplyTests.ALoneFlywheelGivesNoMoreThanItLosesAndCoastsAtCutIn` |
| SS17 | `ShaftSupplyTests.ADriveNearTheRatingRunsAsItDoesOnTheMains` |
| SS18 | `ShaftSupplyTests.TwoSourcesOnOneShaftShareItsEnergy` |
| SS19 | `ShaftSupplyTests.AJetAndASourceOnOneShaftShareItsEnergy` |
| SS20 | `ShaftSupplyTests.AStoppedGeneratorSleepsAndSuppliesWhenDrivenAgain` |
| SS21 | `ShaftSupplyTests.AReadThatOverdrawsOrOverfillsTheCollectedWorkIsRefused` |
| SS22 | `ShaftSupplyTests.ASavedMachineWithAShaftSourceLoadsAndSupplies` |

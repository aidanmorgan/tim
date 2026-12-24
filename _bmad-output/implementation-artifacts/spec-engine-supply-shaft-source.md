---
title: 'A supply source paid by shaft work (ENGINE-SUPPLY-SHAFT-SOURCE)'
type: 'feature'
created: '2026-12-24'
status: 'in-progress'
baseline_revision: '7a349f880c47151e80a1722cb07dfa72a787d3fd (origin/main)'
review_loop_iteration: 0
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
- **Owner items:** none. No scope cut or gate waiver.

<intent-contract>

## Intent

**Problem:** a supply source can pay only from its own store or without limit (ENGINE-SUPPLY-DEMAND D4). No source converts shaft work into supply, so EL-233 (Generator) cannot be declared, and a battery charged by a crank, the card's disqualifier, is the only stand-in.

**Approach:** add a third payment kind, `Shaft`, to the one source payment table. Its tick offer comes from its committed shaft speed; the work it pays is owed back to its shaft and taken by one resisting row on the declared coordinate in the next substep. The airflow shaft row is generalised in place into that one coordinate-paid row family.

## Boundaries & Constraints

**Always:**
- The drive ledger, source reservation, unmet-share rounds and charge rule stay ENGINE-ROW-KERNEL's and ENGINE-SUPPLY-DEMAND's; this slice only adds where one source's offer comes from and what its debits cost its shaft.
- The grant is the offer at L2T, a tick's energy at every cadence (power × dt), like every other grant.
- Closed sets are enums routed by tables (`ElectricalSourcePayment`, `RowSourceTable`); undefined raw values are refused at each decode.
- Tests run the real compiled simulation through `LawScene` and assert relations with literal oracles; each tolerance names the defect it excludes.

**Never:**
- A store, a battery or a carried energy credit for the loads; a second row family or brake law; a per-element branch; a fallback for old source rows.
- Hashes, byte identity, copied production constants or skipped tests.

## I/O & Edge-Case Matrix

| Input | Outcome |
| --- | --- |
| Shaft committed at or above cut-in, enabled | Offer max(0, min(η·τ_max·\|ω\|, P)·dt − η·C), C the capped remainder carried past the last tick; powered while that offer is positive |
| Shaft below cut-in (or a Run's first tick) | Offer 0, unpowered, owed work dropped |
| Loads debit the source | Each substep's debit ÷ η joins the owed work O; the next substep's row brakes the shaft by at most min(τ_max·h, O/\|ω\|) |
| No load, or a holding drive within its allowance | Nothing debited, no row, the shaft keeps its speed |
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
- `CuriousContraptions.Abstractions/PhysicsElectricalRead.cs`: `ElectricalSourceRead` carries the committed shaft offer and owed work; `Charged` reads the route.
- `engine/gpu/PhysicsGpuAbi.Electrical.cs`: the source row grows to 80 bytes; shaft declaration inside the declaration bytes; owed work and offer in the state.
- `engine/gpu/WorkshopPhysicsCompiler.cs`, `engine/gpu/PhysicsDeclarations.cs`, `engine/gpu/PhysicsReadValidation.cs`, `engine/gpu/WorkshopWireFlatBuffers.cs`, `engine/gpu/WorkshopWireFlatBuffers.Compiled.cs`, `schemas/workshop_wire.fbs`, `tools/e2e/workshop-wire.ts` if its mocks need the new fields.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs` (grant-time debits per source), `.RowLedger.cs` (lane debits and the owed-work commit), `.RowAirflow.cs` (allowances filtered by table), `.RowCapture.cs` (the shaft sources' rows join L2S), new `.ShaftSupply.cs`; `Rows/CouplingRowAssembly.cs`, `Rows/RowAssembler.cs`, `Rows/RowKinds.cs`.
- `CuriousContraptions.Bundle/SupplyBundleValidation.cs`; `CuriousContraptions.Bundle/RunControlBindings.cs` (a shaft source's ratings are not run-controlled).
- Tests: new `CuriousContraptions.tests/ShaftSupplyTests.cs`; LawScene `ShaftSource`; wire, read and bundle tests where they enumerate payment kinds.
- Docs: `docs/design/multi-domain-simulation.md` §1, §2, §4; `docs/design/physics-core-and-soa.md` (§5.5 row table, box rows, canonical row order); `docs/design/architecture-and-isolation.md` (L2S row, acyclicity); `docs/planning/elements/EL-233-generator.md` row 64; records.

### Decisions

- **S1 Payment kind.** Decided 24 Dec 2026 by the implementer under coordinator delegation. `ElectricalSourcePayment.Shaft = 2` joins {Store, Unlimited} in C#, the schema enum and the ABI. `SupplySourceShaftDescriptor(Coordinate, PowerLimit, MaxTorque, CutInSpeed, Efficiency, Enable)` names one of the package's revolute coordinates and five of its parameters. The story's `Port` is not added: unlike the airflow coordinate input, whose port decides whether a jet is connected, a generator converts whatever turns its own coordinate, so a port field would gate nothing and be read by nothing (the sibling's D6 deleted such fields).
- **S2 The law.** Decided 24 Dec 2026 by the implementer under coordinator delegation (story design input; F1 and F2 applied). A shaft source holds no balance: it pays each debit in full and records it. Each substep k: D_k is the work debited from it, its grant-time debits (storage charging, standing draws) counted 1/N and its lane debits at L8 in full. The row in substep k is bounded by min(τ_max·h, O_k/|ω|) (τ_max·h at rest), O_k the owed work entering it; after the solve the row's absorbed work a_k = max(0, −λ·J·v_after) gives the capped remainder C_k = max(0, O_k − a_k) and O_{k+1} = C_k + D_k/η. At tick end the source's next offer is max(0, min(η·τ_max·|ω|, P)·dt − η·C_last) when the committed |ω| ≥ cut-in, otherwise 0 with O dropped. Only the capped remainder, never the in-flight debit D_last/η, reduces the offer (F1); the offer is clamped at 0 (F2). Bound: delivery not backed by absorption is η·(O at the end plus O dropped at cut-in).
- **S3 One committed offer.** Decided 24 Dec 2026 by the implementer under coordinator delegation. L8 commits, after the tick's last substep, the source's next offer in joules at the world's fixed cadence, with O. The main thread's route closure (`ElectricalSourceRead.Charged`) and the engine's L2T offer read that one value through the payment table, so powered ⇔ offer > 0 by construction (F2); `Turning` is that test, not a second field. The committed offer is 0 at admission, so a Run's first tick offers nothing; a source is powered from the tick after its shaft first commits turning. C is consumed in the substep that computes the offer and is not stored, so the two quantities the law keeps (C for the offer, O for the brake) are never collapsed.
- **S4 One coordinate-paid row.** Decided 24 Dec 2026 by the implementer under coordinator delegation. `RowFamily.ShaftPaidAirflowRow` becomes `RowFamily.ShaftPaidRow`; `CouplingRowAssembly.ShaftPaidRow` takes its source table and a substep energy E, bound min(τ_max·h, E/|ω|): a jet passes P_shaft·h (its row unchanged), a supply source passes O. `RowSourceTable.ElectricalSources` follows `AirflowSources` in the canonical table order. L8 records jet allowances only from `AirflowSources` rows and owed work only from `ElectricalSources` rows. A source with O = 0 emits no row.
- **S5 Domains.** Decided 24 Dec 2026 by the implementer under coordinator delegation. Bundle: the five parameters are distinct; power limit Real W > 0; maximum torque Real N·m > 0; cut-in speed Real rad/s > 0; efficiency Real None with range in (0, 1]; the coordinate is a revolute of the package. Admission: the same domains in f32 (cut-in at most the spin clamp, 128 rad/s), and the coordinate is an admitted revolute whose body B the source's owner owns. A Store or Unlimited source carries no shaft payment and a Shaft source carries no capacity or initial charge.
- **S6 Presentation.** Decided 24 Dec 2026 by the implementer under coordinator delegation. A shaft source holds no balance, so the existing D12 rule refuses a charge binding on it; `CommittedSupply` reads `Available`.

### Overlap

Lanes ENGINE-CAPABILITY-INSTANCES C2/C3 and ENGINE-STATE-DELTAS run in parallel. Shared files: `schemas/workshop_wire.fbs` and generated code, `PhysicsGpuAbi*`, `WorkshopPhysicsEngine.RowCapture.cs`, tracking docs. This slice avoids `WorkshopPhysicsEngine.Compliant.cs`, `PhysicsInteractionSnapshot`, `SceneGeometry`, `SnapSockets`, the socket rules of `BundleValidator`, `Rows/StateDeltaChannel.cs`, `MassChange.cs` and the mass lanes of `PhysicsGpuAbi.ValidateBodyDeclarations`.

## Tasks & Acceptance

One group: S1–S6, then acceptance, docs, the full round and records.

**Acceptance** (story rows (a)–(f) as SS1–SS6; story parameters η 0.8, τ_max 10 N·m, cut-in 1 rad/s, 60 W unless stated; frictionless hinges; 120 Hz unless stated; oracles in run log E1):
- **SS1 (a)** flywheel 1 kg·m² at 20 rad/s charging an empty 100 J store at 100 W, 1 s: gain ÷ flywheel loss in [0.72, 0.89] (defects: no η, 1.0; η twice, 0.64; band at half of each gap from 0.80); gain ≤ 0.8 × loss + 0.15 J (S2's bound: the unbacked delivery is η·O at the window's end, at most one substep's debit, 60 W × 1/480 s = 0.125 J, with no capped remainder at 3.75 N·m of 10; 0.025 J for solver rounding; the row's charge λ·|ω_after| is at most the kinetic energy it removes, so measuring loss by kinetic energy only loosens it; defect: no η, gain − 0.8·loss ≈ 12 J).
- **SS2 (b)** below rated: 100 kg·m² at 6 rad/s, a 30 W standing draw, 1 s: 30 J ± 2 % delivered (start-up tick and offer 48 W ≥ 30 W) and flywheel loss 37.5 J ± 2 % (defects in the brake: no η, 30 J; η twice, 46.9 J).
- **SS3 (c)** cut-in: 1000 kg·m² at 0.95 rad/s: no delivery to a 5 W draw and the source reads unavailable on every tick; at 1.05 rad/s it reads available from the first tick's commit and delivers 5 J ± 2 % in 1 s, the first tick unsupplied; neither is available as admitted (defect: a cut-in ignored, or applied to the wrong side).
- **SS4 (d)** a shaft spun into a travel stop and held there: once a tick commits it below cut-in the store it charges gains nothing on any later tick; before that it gained (defect: a crank battery, charging after the shaft stopped).
- **SS5 (e)** no load: a 20 rad/s 1 kg·m² flywheel keeps its speed exactly-to-rounding (≥ 99 %) for 2 s with nothing debited; a holding drive on the source keeps its 1 kg load within the 0.5 mm Joint Rest Error of where it caught it, from 0.25 s to 2 s, and the flywheel keeps ≥ 99 % of 20 rad/s (defect: braking by grant, about 50 %). **Departure from story row (e)** (Decided 24 Dec 2026 by the implementer under coordinator delegation): the story measures the 0.5 mm from the authored start. S3 leaves a Run's first tick unsupplied, so the load falls freely for that tick and is caught 0.67 mm down, and Constraints §2's arrival rule leaves a drive that starts arrived there until its error passes 1 mm. The row therefore bounds the hold from the catch at 0.5 mm and the whole fall at 1 mm.
- **SS6 (f)** capped brake while decelerating: 0.5 kg·m² at 7.5 rad/s charging at 100 W until the shaft commits below cut-in: gain ≤ 0.8 × loss + 0.06 J. Recursion (run log E1): carried remainder −0.03 J, remainder dropped +0.34 J at 120 Hz, so 0.06 J separates them with margin on both sides.
- **SS7 (F1 cadence)** a 100 kg·m² flywheel at 20 rad/s charging a 1000 J store at 100 W for 1 s at 60, 120 and 240 Hz: delivered ≥ P·(1 − 1/F)·(1 − 0.01), the closed-form floor of a saturated offer less the start-up tick, and ≤ P·1 s (defects: F1's 0.89, 0.80, 0.67 of P·t), and the three agree within 2 %.
- **SS8 (lane debits)** a moving revolute drive (5 N·m, rated 4 rad/s, target 2 rad/s, a 1 N·m friction hinge) paid by the source on a 10 kg·m² 20 rad/s flywheel for 1 s: the source's summed committed debit is positive and the flywheel loss is that debit ÷ 0.8 ± 5 % (defects: no brake for L8 lane debits, loss 0; no η, loss = debit).
- **SS9 (refusals)** at admission: a shaft source with η 0 or 1.5, τ_max 0, cut-in 0 or above the spin clamp, or a coordinate its owner does not own; a Store source carrying a shaft payment; a Shaft source without one or carrying capacity. At bundle validation: a shaft source's out-of-domain or repeated parameters, a non-revolute or missing coordinate, and a charge binding on it; its four ratings count as bound outside the run-control lanes, its enable as the source-enable lane. At decode: an undefined payment kind in the ABI row and on the wire, and a shaft row naming no revolute, with η above 1 or relabelled Unlimited.
- **SS10 (wire)** a shaft source's declaration and committed read round-trip through the wire with every field.
- **SS11 (airflow unchanged)** the airflow shaft tests (`ShaftPaidJetAllowanceTests`, `AirflowShaftRatingTests`, `AirflowSupplyIntegrationTests`, `AirflowRuntimeTests`) pass unchanged; in a scene with both a shaft-paid jet and a shaft source each shaft loses within 2 % of what it loses with the other idle (defect: one table's absorbed work credited to the other).
- **SS12 (package on the device)** a package declaring a shaft source, turned by a Battery-fed Motor through a mechanical link, supplies a second Motor to its 6 rad/s ± 2 % while its shaft turns; with the Battery switched off it reads unavailable, leaves that Motor unsupplied and pays nothing; Reset returns it to offer 0 and owed work 0 and the machine runs again. Every tick passes the device's candidate and read checks.
- **SS13 (discard)** with every tenth tick discarded and advanced again, the flywheel loses what it loses without, within 0.05 J (defect: a discarded tick billed again, 7.5 J).

## Spec Change Log

1. 24 December 2026: created at `7a349f88` (run log E1).
2. 24 December 2026, replacement implementer: SS3's availability tick stated exactly; SS5 measured from the catch (departure recorded in the row); SS9 names its decode and run-control cases; SS11's shared-scene case, SS12 and SS13 added; `RunControlBindings.cs` joins the owned files (run log E2).

## Design Notes

**Element-free answers.** *Behaviour:* a payment kind and a row family, no element named. *Reusable:* any package declares a shaft source as data. *Declared:* coordinate and parameters. *Execution:* L2T offer from committed state; L2S/L4 row; L8 owed work and next offer. *Ownership:* the payment table owns the offer; the row assembly owns the brake. *Generality:* one row law for jets and sources. *Deleted:* `RowFamily.ShaftPaidAirflowRow`. *Uncertain:* none.

**Deletes:** `RowFamily.ShaftPaidAirflowRow` (renamed in place), the 64-byte source row layout.

## Verification

- Incremental `dotnet build CuriousContraptions.tests`, scoped `dotnet test --no-build --no-restore --filter FullyQualifiedName~ShaftSupplyTests`.
- One full round on the committed candidate into `.tools/ss/round/` (env, five builds with 0 warnings, every test project 0 failed 0 skipped, registration filter, maintainability, diff-check, e2e `tsc --noEmit`).

### Acceptance-to-test table

| Row | Test |
| --- | --- |
| SS1 | `ShaftSupplyTests.AFlywheelChargingAStorePaysForEachJouleWithItsShaftWork` |
| SS2 | `ShaftSupplyTests.ABelowRatedDrawBrakesTheShaftByItsPowerOverEfficiency` |
| SS3 | `ShaftSupplyTests.AShaftBelowCutInSuppliesNothingAndAboveItSuppliesItsDraw` |
| SS4 | `ShaftSupplyTests.AShaftStoppedByATravelStopStopsCharging` |
| SS5 | `ShaftSupplyTests.WithNoDebitTheShaftKeepsItsSpeed` |
| SS6 | `ShaftSupplyTests.ACappedBrakeCarriesItsRemainderUntilCutIn` |
| SS7 | `ShaftSupplyTests.SaturatedDeliveryIsThePowerLimitAtEveryCadence` |
| SS8 | `ShaftSupplyTests.AMovingDrivesDebitsBrakeTheShaft` |
| SS9 | `ShaftSupplyTests.OutOfDomainShaftSourcesAreRefusedAtAdmission`, `ShaftSupplyTests.AnInconsistentShaftRowIsRefusedAtDecode`; `SupplyDemandTests.AnUndefinedPaymentKindOrAnUnlimitedSourceWithAStoreIsRefused` (undefined kind); `BundleValidatorTests.AShaftSourceNamesFiveTypedParametersAndOneOfItsHinges` |
| SS10 | `ShaftSupplyTests.AShaftSourceRoundTripsThroughTheWire` |
| SS11 | the named airflow classes, unchanged; `ShaftSupplyTests.AShaftPaidJetAndAShaftSourceEachBrakeTheirOwnShaft` |
| SS12 | `ShaftSupplyTests.ADeclaredGeneratorSuppliesAMotorOnlyWhileItsShaftIsTurned` |
| SS13 | `ShaftSupplyTests.ADiscardedTickIsPaidOnce` |

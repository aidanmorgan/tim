---
title: 'Supply granted per tick and shared across consumers and routes (ENGINE-SUPPLY-DEMAND)'
type: 'feature'
created: '2026-12-20'
status: 'ready-for-dev'
baseline_revision: 'planning: 20a1f40f (origin/main); implementation: published main once it contains ENGINE-ISLANDS-SLEEP, captured at dispatch'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
warnings: ['oversized']
deferred: []
---

<a id="supply-demand-planning-record"></a>
## Planning record

- **Planned 20 December 2026** by the planning agent launched by the coordinator in worktree `lane-supply-demand`, branch `engine-supply-drive-demand`, at origin/main `20a1f40f`. Source: [epics.md, Story ENGINE-SUPPLY-DEMAND](../planning-artifacts/epics.md#story-engine-supply-demand-supply-granted-per-tick-and-shared-across-consumers-and-routes). Sources read and the probe's raw citations: [run log E1](run-logs/spec-engine-supply-drive-demand.md#e1-planning-sources).
- **Decisions** are recorded in the Code Map, each "Decided 20 Dec 2026 by the coordinator under owner delegation" (owner delegation of engine design, 3 December 2026; game intent: a playable physics puzzle in which every stored joule is spent once and every supplied part visibly stops when its supply is spent).
- **Owner items:** none. No scope cut or gate waiver is needed. The shaft-paid source (G3) carries a pre-authorised split (Tasks), which is a sequencing choice, not a cut.
- **Sequencing:** implementation starts from published main after ENGINE-ISLANDS-SLEEP lands (it publishes first; see [overlap](#supply-demand-overlap)). One merge of main, at the publish token.

<intent-contract>

## Intent

**Problem:** ENGINE-ROW-KERNEL built the drive ledger, but only power-rated electrical sources reach it. A drive cannot be paid by an energy store on its route (the store branch of `BudgetResolver.Resolve` is reached by no Run, `deferred-work.md#store-paid-drive-branch`); no unlimited source, standing draw or shaft-paid source exists; and the electrical node ratings (`RatedVoltage`, `Resistance`, `Capacitance`, `MaxPower`) are checked finite and read by nothing (`deferred-work.md#unread-electrical-node-ratings`). The story's *Present today* paragraph predates ENGINE-ROW-KERNEL and is stale: drive lanes, the per-tick grant and the empty-source rule are delivered.

**Approach:** Extend where the ledger's grants come from, never the ledger:
- a **Store supply node** puts an `EnergyStore` on a route; a drive whose closed route reaches it gets that store as its row's store payer, so the existing store branch pays it;
- a **source payment kind** (Store, Unlimited, Shaft) on the one supply source, routed by one table;
- a **standing-draw consumer target**, one more lane on its source's reservation;
- the **shaft-paid source** reuses the one coordinate-paid row law of the shaft-paid airflow source;
- the node ratings are **deleted**.

## Boundaries & Constraints

**Always:**
- The drive ledger, the reservation order, the cap and the charge rule stay ENGINE-ROW-KERNEL's ([Multi-Domain §1](../../docs/design/multi-domain-simulation.md#drive-ledger)); this slice only supplies payers.
- Every new grant is power × dt at L2T at every cadence; a store node offers its balance share, not a per-tick grant.
- Every closed set is an enum end to end and is routed by a table (payment kind, node kind, consumer kind); undefined raw values are refused at decode with a typed reason.
- Tests run the real compiled simulation through `LawScene` or packages and assert relations; each tolerance names the gameplay defect it excludes ([failure notes](../../docs/testing-guidance.md#failure-notes)).

**Never:**
- A second allocator, a per-element branch, a "store source" that duplicates `ElectricalSource`, or a fallback that keeps node ratings readable.
- A stored credit inside a shaft-paid source beyond one grant period (EL-233's disqualifier: a crank-charged battery).
- Hashes, byte identity, copied production constants or skipped tests.

## I/O & Edge-Case Matrix

| Input | Outcome |
| --- | --- |
| Drive route reaches a payable store node | Row paid by the store's balance share (B_share) |
| Store node at dust or inert | Route not powered; drive has no row; reading consumers see no supply |
| Drive route reaches a source and a store node | One payer set: lanes plus one store |
| Drive route can reach two store nodes | Refused at compile (`SupplyRejection.AmbiguousDriveStore`) |
| Store node reaches a storage, standing-draw or continuous-work target | Refused (`SupplyRejection.StoreNodeTarget`) |
| Unlimited source | Offers P·dt every tick, always charged, balance never reduced |
| Full energy store on a charging lane | Requests 0; debited 0 |
| Standing draw on a dust source | No request, no debit; consumer reads unpowered |
| Shaft source, shaft at rest | Not powered |
| Shaft source turning, no load | No resisting row; shaft free |

</intent-contract>

## Code Map

Symbols are cited at `20a1f40f`; line numbers in the story are stale and are not used.

### Capability probe

**Present and exercised:**
- Drive lanes on the source reservation and their split: `WorkshopPhysicsEngine.Supply.GrantTickSupply`, `DriveRequest.Split` (`Rows/LedgerPayers.cs`); `DriveRequestSplitTests`, `DriveLedgerGrantTests`.
- Storage charging lanes with a headroom clamp, so a full store requests 0: `CollectStorageRequests`; `ElectricalSupplyTests.OversizedRequestedTotalStillSharesAFiniteAllowanceAndFullRecipientsRequestNothing` (built level).
- Empty source offers nothing and closes no route: `Offer` (`ElectricalSourceRead.IsCharged`), `CompiledSupplyGraph.Powered`; `DriveRequestSplitTests.AnEmptySourceOffersNothingToALaneTheTickInputsHoldOpen`.
- Store debit for any row's store payer: `CommitRowLedger` (`StorePayment` on `_ledgerPayers.Debited`); `RowDebitTests`.
- Shaft-paid row and its one-period allowance: `CouplingRowAssembly.ShaftPaidRow`, `ShaftAllowances` (`Rows/AirflowStep.cs`); `ShaftPaidJetAllowanceTests`.
- Payable and inert tests: `StorePayable` (`EnergyStoreValues.cs`).

**Present, untested by a Run:** the store branch of `BudgetResolver.Resolve` (want, balance share, holding cap, `Unpaid`), `ResolveKicks` after reservations and `ReserveShot`, exercised only by built tables (eleven cases in `#store-paid-drive-branch`). This slice adds the Runs (SD3, SD4, SD11) and deletes the built cases.

**Missing (delivered here):** store supply node and drive store payer (`LedgerProvision.Assign` sets no `StorePayer` for drives); source payment kinds; standing-draw target; shaft-paid source; deletion of node ratings. None is a solver-law change: the ledger is untouched. The wire schema and worker ABI changes are this engine slice's own deliverable.

**Direct consumers that change:** the 20 packages declaring `ElectricalNodes` (run log E1); `SignalLamp` (drops its Electrical domain and project reference); `elements/Battery` (payment member); `BundleValidator.Electrical`, `SignalBundleValidation` oscillator check, `SupplyBundleValidation`, `RunControlBindings`, `BundleSchema`; `WorkshopPhysicsCompiler.ElectricalSourceFor`, `CompiledIdentityMap`, `DeclaredPhysics`, `WorkshopSupplyCompiler`, `CompiledSupplyGraph.Resolve` and `TickControlComposition.Compose`; `WorkshopGpuDevice` compose call; the wire encoders and generated bindings.

**Open owner decisions:** none.

### Files (owned scope)

Abstractions:
- `CuriousContraptions.Abstractions/SupplyContractValues.cs`: `SupplyStoreDescriptor(Id, Store)`; `SupplySourceDescriptor(Id, Payment)` with closed `SupplySourcePayment` subtypes `SupplySourceStoreDescriptor` (today's record, moved under it), `SupplySourceUnlimitedDescriptor(PowerLimit, Enable)`, `SupplySourceShaftDescriptor(Coordinate, Port, PowerLimit, RatedShaftSpeed, Efficiency, Enable)`; `SupplyStandingDrawTarget(Power)`.
- `SupplyRoutes.cs`: a `Store` node route row (Output terminal, carries a store); a `StandingDraw` consumer route row.
- `SupplyValues.cs`: `SupplyNodeKind.Store`; `SupplyConsumerKind.StandingDraw`; `SupplyNodeDeclaration.Store`; `SupplyResolution.DriveStores`, `StandingDrawRoutes`.
- `TickControlValues.cs`: `PhysicsTickInputs.DriveStores` (energy-store handle or −1 per slot) and `StandingDrawRoutes`; `Supplied(slot)` true for a closed source or a store payer; `Validate` covers both.
- `ElectricalSourceValues.cs`: `ElectricalSourcePayment {Store, Unlimited, Shaft}` on `ElectricalSourceDeclaration`, validated per kind; `StandingDrawDeclaration`, `StandingDrawBinding`.
- `PhysicsElectricalRead.cs`: `ElectricalSourceRead` carries its payment kind and the committed `Turning` flag; `Charged` routes through the payment table.
- `ElectricalContractValues.cs`: delete `ElectricalNodeDescriptor` and `ElectricalRole`.
- `BundleServices.cs`: `ElectricalPayload` loses `Nodes`. `CuriousContraptions.Abstractions.Electrical/ElectricalContracts.cs`: delete `IElectricalElement`; `ISupplyElement` derives from `IPuzzleElementDeclaration` and is the Electrical domain marker for `BundleSchema.cs:24`, `PackageReferenceTests.cs:40` and `BundleRoundTripTests.cs:341`.
- `CompiledRuntimeContracts.cs`: `ICompiledSupplyGraph.Resolve` gains the committed energy-store read.

Engine and wire:
- `engine/gpu/SupplyRoute.cs`: store node admission and powered state (payable test on the committed `PhysicsEnergyStoreRead`), drive store resolution, standing-draw routes; `TickControlComposition.Compose`.
- `engine/gpu/WorkshopSupplyCompiler.cs`: `CompileNode` store case; `Consumer` standing-draw case; `StorageBindings` gains `StandingDrawBindings` and `DriveStoreBindings` (refusals above).
- `engine/gpu/ElectricalSourceDeclaration.cs`, `ElectricalSupply.cs`: the payment route table (offer, charged, debits); unlimited and shaft offers.
- `engine/gpu/PhysicsGpuAbi.Electrical.cs`: payment kind in the source row's padding at offset 28; the shaft credit and the `Turning` flag in the state padding at 52 and 56; standing-draw and shaft-source sections. Offsets are re-derived after ENGINE-ISLANDS-SLEEP's 192-byte body record lands.
- `engine/gpu/WorkshopPhysicsCompiler.cs` (`CompileElectricalSources`, `ElectricalSourceFor`), `CompiledIdentityMap.cs`, `DeclaredPhysics.cs`, `WorkshopConnections.cs`.
- `schemas/workshop_wire.fbs` (`CapabilityElectricalSourceDeclarationRecord.payment`, shaft and standing-draw records, `CapabilitySupplyNodeDeclarationRecord.store`, `ElectricalSourceRecord.payment` and `.turning`), the generated C# and TS, `tools/e2e/workshop-wire.ts`, `engine/gpu/WorkshopWireFlatBuffers.Compiled.cs`.

Simulation:
- `WorkshopPhysicsEngine.Supply.cs`: standing-draw lanes in `GrantTickSupply` (debited whole at grant, as storage credit is); payment-kind offers; shaft credit per tick.
- `Rows/LedgerProvision.cs`: `Assign` sets a drive row's `StorePayer` from `DriveStores`.
- `Rows/BudgetResolver.cs`: reports each store whose unreserved balance fails `Delivers` after the pre-L4 reservations; `WorkshopPhysicsEngine.Supply.cs` turns each report into a `WakeCause.DriveCommand` request through ENGINE-ISLANDS-SLEEP's `WakeRequests` (their API, unchanged) for the drives in `DriveStores` (D10, W2).
- `WorkshopGpuDevice.cs`: compose with `PhysicsGpuAbi.ReadEnergyStores` of the committed world.
- G3: `Rows/CouplingRowAssembly.cs` (`ShaftPaidRow` over a source table), `Rows/RowKinds.cs` (`RowFamily.ShaftPaidRow`, `RowSourceTable.ElectricalSources`), `Rows/AirflowStep.cs` (`ShaftAllowances` keyed by table and slot, period per payer), `Rows/RowAssembler.cs`, `WorkshopPhysicsEngine.RowAirflow.cs`, `.RowCapture.cs`.

Bundle and packages:
- `CuriousContraptions.Bundle/BundleValidator.cs` (`Electrical()` loses the finite checks and the `Nodes.Count == 0` refusal), `SignalBundleValidation.cs` (oscillator keyed on its `SupplyConsumerDescriptor` bound to its `SupplyInput`), `SupplyBundleValidation.cs`, `RunControlBindings.cs`, `BundleSchema.cs`.
- The 20 packages listed in run log E1; `elements/SignalLamp/SignalLamp.csproj` drops the Electrical reference; `elements/Battery` moves its store under `Payment`.

Tests:
- New `CuriousContraptions.tests/SupplyDemandTests.cs` and `BatteryDriveDemandTests.cs`; `MotorTests` (B1–B4); `WorkshopPhysicsLawTests.cs` LawScene (`StoreNode`, `Source(payment)`, `StandingDraw`, `ShaftSource`).
- Rewritten or deleted: `DriveLedgerResolutionTests`, `RowDebitTests` (the eleven built cases), `BundleValidatorTests`, `SignalBundleValidatorTests`, `MechanicalProductAdmissionTests`, `BundleRoundTripTests`, `PackageReferenceTests`, `RevoluteDriveTests`, `DirectionalCompositionTests`, `ComposableSupplyRoutingTests`, `ExactCapabilityControlsTests`, `SourceStoreInstanceTests`, `ElectricalSupplyTests` (node-carrying fixtures only).

Docs:
- `docs/design/multi-domain-simulation.md` §1 and §2 notes (landed with this plan); element cards EL-199, EL-196 (B5–B7), CAT-051, CAT-042, EL-233 status lines; `deferred-work.md` (`#store-paid-drive-branch`, `#unread-electrical-node-ratings` resolved); engine-stories-index row 7; `TODO.md`; `sprint-status.yaml`.

### Decisions

- **D1 Store on a route.** Decided 20 Dec 2026 by the coordinator under owner delegation. A `Store` supply node references one `EnergyStore` and is powered while that store passes the payable test at tick start. A drive whose closed route reaches it gets the store as its row's `StorePayer` (B_share, no power limit on that route). Packages with internal stores (EL-234 stamina, EL-095 magazine) declare the node inside their own supply graph; no player wiring is needed. *Why:* the ledger already pays a store payer; only routing was missing.
- **D2 One store per drive; store node targets.** Decided 20 Dec 2026 by the coordinator under owner delegation. A drive that can reach two store nodes is refused at compile (§1 allows at most one store B_share). A store node feeds drives and reading consumers (logic, transmissions, no-target); storage, standing-draw and continuous-work targets reachable from it are refused. *Why:* store-to-store charging and a route-fed jet would duplicate `StorageBindings` and `StoredAirflowInput` (a second path).
- **D3 Sharing one store across kinds.** Decided 20 Dec 2026 by the coordinator under owner delegation. A store shared by a store node, a `FiniteWorkActuator`, a `ContactWork` or a `StoredAirflowInput` is resolved by the existing reservation order (full shots, airflow by request, L4 rows by demand, kicks). This answers the story's airflow planning input; nothing new is decided.
- **D4 Payment kind.** Decided 20 Dec 2026 by the coordinator under owner delegation. One `SupplySourceDescriptor` with a closed payment member: Store (today's), Unlimited, Shaft. The engine routes offer, charged and debit through one `ElectricalSourcePayment` table. Unlimited offers P·dt and is always charged; its balance is never reduced, and its committed debit records the work paid. *Why:* "an unlimited source is a declared kind", not an infinite capacity.
- **D5 Standing draw.** Decided 20 Dec 2026 by the coordinator under owner delegation. `SupplyStandingDrawTarget(Power)` (W), bound to at most one potential source like storage. Its request P·dt is one lane of that source's reservation; its grant is debited whole at grant time. *Why:* the §1 name `StandingDraw`; "requested, granted, debited and committed as a grant".
- **D6 Delete node ratings.** Decided 20 Dec 2026 by the coordinator under owner delegation. `ElectricalNodeDescriptor`, `ElectricalRole`, the `IElectricalElement` interface and `ElectricalPayload.Nodes` are deleted; `ISupplyElement` becomes the Electrical domain marker; `SignalLamp`, the only node-only package, loses its Electrical domain. *Why:* turning ratings into drains would give 20 delivered parts unauthored drains (pusher 400 W) and change delivered lessons; standing demand is declared explicitly (D5).
- **D7 Can accept nothing.** Decided 20 Dec 2026 by the coordinator under owner delegation. The storage headroom clamp is the rule: a target that can accept nothing requests 0. ENGINE-THERMAL's heat target adds its capacity to the same request formula; no new abstraction.
- **D8 Work target.** Decided 20 Dec 2026 by the coordinator under owner delegation. The electrically fed airflow lane is today's only cross-domain work target; its debit is its granted energy taken (SD12). Liquid and gas targets belong to their stories.
- **D9 Shaft-paid source.** Decided 20 Dec 2026 by the coordinator under owner delegation. One coordinate-paid row law with data: bound min(P_draw/(η·ω_r), P_draw/(η·|ω|))·h, P_draw = min(P_rated, demand ÷ period), and an allowance of η times the work the row absorbed in the previous period, expiring after it. A jet's demand is P_shaft per substep (η = 1); a source's is its lane requests per tick (no load, no row). The source is powered while enabled and a committed `Turning` flag, written at L8 from the coordinate's speed against the rest speed, is set; its first turning tick offers 0. *Why:* EL-233; no stored energy outlives the shaft; `Resolve` needs no new input.
- **D10 Supplied and wakes.** Decided 20 Dec 2026 by the coordinator under owner delegation. `Supplied(slot)` includes a store payer, so ENGINE-ISLANDS-SLEEP's supply-change wake (`WakeCause.DriveCommand`) fires when a store node or source changes powered state (W1). One producer is added: after a substep's pre-L4 reservations, a store whose unreserved balance fails `Delivers` requests `WakeCause.DriveCommand` for the bodies of every drive whose `DriveStores` entry is that store (W2). *Why:* a jet's reservation can leave a holding row unpaid while the store stays payable at commit.
- **D11 "No power rating" in SD2.** Decided 20 Dec 2026 by the coordinator under owner delegation. A prismatic drive's `MaxPower` stays required and finite; SD2 declares one far above F_max·v_max, which gives the stated 100.01 W rating. No declaration change.

<a id="supply-demand-overlap"></a>
### Concurrency and overlap

- **ENGINE-ISLANDS-SLEEP (lane `tqc-b`, publishes first).** Shared files: `WorkshopPhysicsEngine.Supply.cs` (their two lines), `WorkshopPhysicsEngine.cs` (`SupplyClosed` from `inputs.Supplied`), `Rows/RowAssembler.cs`, `Rows/RowTable.cs` (read only here), `ServoCommands` (read only), `PhysicsGpuAbi*` offsets. Their wake keys on `SupplyClosed`, so D10 needs no edit to `IslandSleep.cs`; W1 proves it. D10's store-keyed producer (W2) only calls their `WakeRequests` with their existing `WakeCause.DriveCommand`. A change in granted supply to an electrically fed jet already wakes through their `DeliveredLoad`.
- **ENGINE-SENSOR-VOLUMES (lane `basketball-seam-flush`).** Shared: `schemas/workshop_wire.fbs` and the generated code, `PhysicsGpuAbi*`, `WorkshopPhysicsEngine.cs`, `RuntimeSources.props`, tracking docs. Different tables; merge at the token.
- **ENGINE-ONE-WAY-INSTALL:** planning only; no overlap.
- **Replan trigger:** if islands-sleep publishes a wake not keyed on `Supplied`, or a `WakeRequests` surface other than its contract's, re-check D10, W1 and W2.

## Tasks & Acceptance

**Execution groups:**
1. **G1 Declarations and the supply graph.** D4, D5, D6, D1–D2 compile and resolution, tick inputs, wire and ABI. Tests: ND1, ND2, U1, the refusal rows of SD3.
2. **G2 Store-paid drives on the ledger.** `Assign` store payer, `Supplied`, the W2 producer; SD1–SD7, SD11, W1, W2; delete the eleven built cases.
3. **G3 Shaft-paid source.** D9; SD9; airflow shaft tests unchanged.
4. **G4 Standing draws, closure and records.** SD8, SD10, SD12, EL-199 B1–B4, EL-196 B5–B7, re-qualification runs, cards, deferred-work, index, TODO.

**Pre-authorised split:** G1+G2+G4 | G3, if G3's row generalisation meets a finding the owner cannot clear in one repair round. The split candidate leaves `SupplySourceShaftDescriptor` absent (no placeholder).

**Acceptance** (story rows numbered SD1–SD10 in story order; the holding row keeps [`supply-demand-holding-drive`](../planning-artifacts/epics.md#supply-demand-holding-drive)):
- **SD1** cadence, store on route: the kernel's rotor at 60/120/240 Hz on a source drawing on its own finite store; inline, the store-node form stalled pushes with F_max at every cadence within 1 % (defect: a share scaled by dt, 2× between cadences).
- **SD2** drive and charging share a 120 W source 100.01 : 100 (box 0.60 m/s, store 6.0 J), as the story states.
- **SD3** drive and kick on one store (kick from 7.9998 J, 2.90 m/s; dust share admits no kick), as the story states; plus the compile refusals of D2.
- **SD4** [holding drive](../planning-artifacts/epics.md#supply-demand-holding-drive): 1 J kept exactly for 2 s; 0 J and 2⁻²⁰ J drop 1.23 m; capacities 0 and 2⁻¹³² refused, 2⁻²⁰ and 2⁻¹³¹ served; 10 s shared with a launcher, then `Fired`.
- **SD5** can accept nothing: a 120 W, 10 J source charging a full 1 J launcher store is debited exactly 0 over 1 s (defect: 1 J per tick, empty by 0.09 s); after the launcher fires, the next tick's debit is positive and the store rises.
- **SD6** empty source: two drives on one 1 J, 120 W source lose supply on the same tick and both spin down with no further debit; an unlimited source keeps both at speed for 10 s with its balance unchanged and debit positive; Reset restores the authored balance (defect: one drive running on the other's residue; an unlimited source stopping).
- **SD7** a source's grant counts only while its own store is payable: 2⁻²⁰ J drops 1.23 m ± 2 % in 0.5 s; 1 J holds within 0.5 mm for 2 s.
- **SD8** a 10 W standing draw on a 1 J, 120 W source leaves 0.5 J ± 2 % at 0.05 s and reads unpowered within one tick of the source's empty test; control, a no-target consumer leaves the balance exactly 1 J for 1 s while reading powered (defect: a rating drain, or no drain).
- **SD9** shaft source (I = 1 kg·m², ω₀ = 20 rad/s, η 0.8, 60 W, empty 100 J store charging at 100 W): over 1 s, store gain ÷ flywheel energy loss lies in [0.72, 0.89] (defects: no η gives 1.0, η applied twice 0.64); shaft at rest charges nothing and reads unpowered; braking the shaft to rest stops charging within two ticks (defect: a crank battery keeps charging); with no load the flywheel keeps 99 % of its speed (defect: a brake with no load). Oracle in run log E3.
- **SD10** 5 W and 20 W draws each alone on a 10 J source drain 1 J and 4 J in 0.2 s, and both on one source 5 J, each ± 2 % (defect: an equal split, 2.5 J each).
- **SD11** (carried, `#store-paid-drive-branch`) a drive on a source lane and a store node: lane alone, store alone, both ample, store short (0.3 J) in both declaration orders, empty store; caps buy lane plus share (run log E3).
- **SD12** (work target) an electrically fed jet's source debit equals the energy the jet took and never exceeds its grant.
- **W1** (sleep overlap) SD4's shared rig with the load's island asleep: the launcher fires, the store drops below payable, the island wakes within two ticks and the load falls more than 0.2 m by 0.25 s (defect: a load floating on a spent store).
- **W2** (sleep overlap, store-keyed) SD4's holding rig with the load's island asleep and a jet on the same store whose per-substep request exceeds its balance, enabled during Run: the load falls more than 0.2 m by 0.25 s (defect: the holding row unpaid while its sleeping load floats, the store still payable at commit). Run log E4.
- **ND1** a package with no electrical nodes is admitted; **ND2** an oscillator whose declared supply consumer is not bound to its `SupplyInput` is refused with its typed reason.
- **U1** an undefined payment kind on the wire, and an Unlimited declaration carrying store parameters, are refused with typed reasons.
- **EL-199 B1–B4** and **EL-196 B5–B7** as their cards state.
- **Re-qualification:** `PoweredGateTests` 208, 224, 241 and `MotorTests` `ASuppliedMotorAtSpeedZeroStaysAtRestWithNoWork`, `ASuppliedMotorThatWinsLiftsItsRopeHungLoadAndChargesOnlyWhatItLifts` pass unchanged in the full round.

## Spec Change Log

1. 20 December 2026: created at `20a1f40f` (run log E1–E3).
2. 20 December 2026: closing advisor check; W2 store-keyed wake producer, D9 `Turning` flag, `IElectricalElement` deletion made explicit, SD9 band, SD1 mapping, decision phrase per decision (run log E4).

## Review Triage Log

None yet.

## Design Notes

**Element-free answers.**
- *Behaviour:* sources, stores and consumers pay drive rows and lanes by reachability; no element is named.
- *Reusable:* any package declares a store node, payment kind or standing draw as data.
- *Declared:* package supply graphs and parameters; enums at every boundary.
- *Execution:* L2T grants and route resolution; L4 ledger unchanged; L8 commit unchanged.
- *Ownership:* the supply graph owns routes; the ledger owns payment; packages own data.
- *Generality:* one payment table, one row law for coordinate-paid payers, one reservation.
- *Deleted:* node ratings, `IElectricalElement`, the eleven built cases.
- *Uncertain:* the shaft-source start-up tick (D9) is a one-tick lag, accepted as game-grade.

**Deletes:** `ElectricalNodeDescriptor`, `ElectricalRole`, `IElectricalElement` and its `ElectricalNodes`, `ElectricalPayload.Nodes`, the `BundleValidator` node checks and refusal, the `Role == Consumer` oscillator key, `RowFamily.ShaftPaidAirflowRow` (renamed in place, no alias), the eleven built-table cases (`DriveLedgerResolutionTests` ×4, `RowDebitTests` ×7) once SD3, SD4 and SD11 prove them, and the stale *Present today* paragraph of the story (noted in place).

**Risks:**
- G3 generalises a published row; the airflow shaft tests must pass unchanged.
- Changing `Resolve` touches every supply test helper; G1 updates them in one pass.
- A store node at the payable boundary may flicker powered; the payable test is the one rule, so no hysteresis is added.
- The 20-package edit is mechanical but wide; the bundle tests are its proof.

## Verification

- `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403 dotnet build CuriousContraptions.tests` (incremental), then scoped `dotnet test --no-build --no-restore --filter FullyQualifiedName~SupplyDemandTests` during work.
- One full local solution round at the end: zero failures, `Skipped: 0`; normal hooks.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`

### Acceptance-to-test table

| Row | Test |
| --- | --- |
| SD1 | `DriveLedgerGrantTests.AGrantBoundDriveTurnsItsRotorOnItsGrantTermAtEveryCadence` and `AStalledGrantBoundDrivePushesWithItsGrantTermAtEveryCadence` (source-store form, unchanged), plus one store-node inline row on the latter |
| SD2 | `SupplyDemandTests.ADriveAndStoreChargingShareOneSourceByTheirRequests` |
| SD3 | `SupplyDemandTests.ADriveAndAKickOnOneStoreReserveTheDrivesShareFirst`; `SupplyDemandTests.ADriveReachingTwoStoresOrAStoreFeedingAStoreIsRefused` |
| SD4 | `SupplyDemandTests.AHoldingDriveHasARowOnlyWhileItsStoreDelivers`; `SupplyDemandTests.AHoldingDriveNeverDrainsALauncherStoreItShares` |
| SD5 | `SupplyDemandTests.AFullStoreRequestsNothingAndResumesWhenItsLauncherDrainsIt` |
| SD6 | `SupplyDemandTests.AnEmptySourceStopsBothDrivesTogetherAndAnUnlimitedOneNeverDrains` |
| SD7 | `SupplyDemandTests.ASourcesGrantCountsOnlyWhileItsOwnStoreIsPayable` |
| SD8 | `SupplyDemandTests.AStandingDrawDrainsItsSourceAndAnUntargetedConsumerDrainsNothing` |
| SD9 | `SupplyDemandTests.AShaftPaidSourceDeliversAtMostItsEfficiencyTimesTheWorkItAbsorbed` |
| SD10 | `SupplyDemandTests.TwoDifferentlyRatedStandingDrawsDrainAtTheirRates` |
| SD11 | `SupplyDemandTests.ADriveOnALaneAndAStoreSpendsThemAsOnePayerSet` |
| SD12 | `SupplyDemandTests.AnElectricallyFedJetIsDebitedWhatItTookWithinItsGrant` |
| W1 | `SupplyDemandTests.ASleepingHeldLoadWakesAndFallsWhenItsSharedStoreIsSpent` |
| W2 | `SupplyDemandTests.ASleepingHeldLoadWakesWhenAJetReservesItsStoresBalance` |
| ND1, ND2 | `BundleValidatorTests.APackageWithNoElectricalNodesIsAdmitted`; `SignalBundleValidatorTests.AnOscillatorWithoutABoundSupplyConsumerIsRefused` |
| U1 | `SupplyDemandTests.AnUndefinedPaymentKindOrAnUnlimitedSourceWithAStoreIsRefused` |
| EL-199 B1–B4 | `MotorTests.TheBatteryPaysExactlyTheMotorsCommittedDriveWork`, `AStalledMotorDrawsOnlyItsStallCharge`, `ADepletedBatteryStopsDrivingAndTheRotorSpinsDown`, extended `ResetRestoresTheAuthoredRotorAndZeroesTheDriveStateAndLamp` and `ASavedMotorLoadsWithItsSpeedTorquePoseAndWireAndSpinsAtItsSavedSpeed` |
| EL-196 B5–B7 | `BatteryDriveDemandTests.ASmallBatterySpentByItsMotorStopsItAndNeverRestartsIt`, `AnEmptyBatteryNeverOperatesAMotor`, `TwoMotorsShareOnePowerLimitAndNeverSpendMoreThanTheStore` |

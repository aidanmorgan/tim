---
title: 'Supply granted per tick and shared across consumers and routes (ENGINE-SUPPLY-DEMAND)'
type: 'feature'
created: '2026-12-20'
status: 'draft'
baseline_revision: 'planning: 20a1f40f (origin/main); implementation: published main once it contains ENGINE-ISLANDS-SLEEP, captured at dispatch'
review_loop_iteration: 1
followup_review_recommended: true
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

- **Planned 20 December 2026** by the planning agent launched by the coordinator in worktree `lane-supply-demand`, branch `engine-supply-drive-demand`, at origin/main `20a1f40f`. Source: [epics.md, Story ENGINE-SUPPLY-DEMAND](../planning-artifacts/epics.md#story-engine-supply-demand-supply-granted-per-tick-and-shared-across-consumers-and-routes). Sources and raw probe citations: [run log E1](run-logs/spec-engine-supply-drive-demand.md#e1-planning-sources).
- **Planning audit (20 December 2026):** failed with 15 findings F1–F15, all accepted by the coordinator; this revision answers each ([run log E5](run-logs/spec-engine-supply-drive-demand.md#e5-planning-audit-repairs)). Status is `draft` until the re-audit passes.
- **Decisions** are in the Code Map. Each records "Decided 20 Dec 2026 by the coordinator under owner delegation" (owner delegation of engine design, 3 December 2026; game intent: every stored joule is spent once and every supplied part visibly stops when its supply is spent).
- **Owner items:** none. No scope cut or gate waiver. The shaft-paid source (G3) has a pre-authorised split (Tasks), a sequencing choice.
- **Sequencing:** implementation starts from published main after ENGINE-ISLANDS-SLEEP lands ([overlap](#supply-demand-overlap)). One merge of main, at the publish token.

<intent-contract>

## Intent

**Problem:** ENGINE-ROW-KERNEL built the drive ledger, but only power-rated electrical sources reach it. A drive cannot be paid by an energy store on its route (the store branch of `BudgetResolver.Resolve` is reached by no Run, `deferred-work.md#store-paid-drive-branch`); no unlimited source, standing draw or shaft-paid source exists; and the electrical node ratings (`RatedVoltage`, `Resistance`, `Capacitance`, `MaxPower`) are checked finite and read by nothing (`deferred-work.md#unread-electrical-node-ratings`). The story's *Present today* paragraph predates ENGINE-ROW-KERNEL and is stale.

**Approach:** Extend where the ledger's grants come from, never the ledger:
- a **Store supply node** puts an `EnergyStore` on a route; a drive whose closed route reaches it gets that store as its row's store payer;
- a **source payment kind** (Store, Unlimited, Shaft) on the one supply source, routed by one table;
- a **standing-draw consumer target**, one more lane on its source's reservation;
- the **shaft-paid source** offers from the committed shaft state and brakes its shaft by the work its source paid, with the shaft-paid airflow row's law;
- the node ratings are **deleted**.

## Boundaries & Constraints

**Always:**
- The drive ledger, reservation order, cap and charge rule stay ENGINE-ROW-KERNEL's ([Multi-Domain §1](../../docs/design/multi-domain-simulation.md#drive-ledger)); this slice only supplies payers.
- Every new grant is power × dt at L2T at every cadence; a store node offers its balance share, not a per-tick grant.
- Closed sets are enums routed by tables (payment kind, node kind, consumer kind); undefined raw values are refused at decode; refusals use the existing closed sets (`WorkshopEditRejection`, `SupplyTopologyRefusal`, `BundleError`).
- Tests run the real compiled simulation through `LawScene` or packages and assert relations; each tolerance names the defect it excludes ([failure notes](../../docs/testing-guidance.md#failure-notes)).

**Never:**
- A second allocator, a per-element branch, a duplicate "store source", or a fallback keeping node ratings readable.
- Energy carried by a shaft-paid source between ticks (EL-233's disqualifier: a crank-charged battery).
- Hashes, byte identity, copied production constants or skipped tests.

## I/O & Edge-Case Matrix

| Input | Outcome |
| --- | --- |
| Drive route reaches a payable store node | Row paid by the store's balance share (B_share) |
| Store node at dust or inert | Route not powered; drive has no row; reading consumers see no supply |
| Drive route reaches a source and a store node | One payer set: lanes plus one store |
| Drive route can reach two store nodes | Refused: `WorkshopEditRejection.PowerInputSupplied` (the existing one-potential-supplier refusal) |
| Store node reaches a storage, standing-draw or continuous-work target | Refused: new `WorkshopEditRejection.StoreRouteTarget` |
| Unlimited source | Offers P·dt every tick, always charged, balance never reduced |
| Full energy store on a charging lane | Requests 0; debited 0 |
| Standing draw on a dust source | No request, no debit; consumer reads unpowered |
| Shaft source below its cut-in speed | Not powered; offers 0 |
| Shaft source turning, nothing debited | No braking |
| Charge binding (threshold or fraction) on an Unlimited or Shaft source | Refused at bundle validation (`BundleError`) |

</intent-contract>

## Code Map

Symbols are cited at `20a1f40f`; line numbers in the story are stale and are not used.

### Capability probe

**Present and exercised:**
- Drive lanes and their split: `WorkshopPhysicsEngine.Supply.GrantTickSupply`, `DriveRequest.Split`; `DriveRequestSplitTests`, `DriveLedgerGrantTests`.
- Storage lanes with a headroom clamp: `CollectStorageRequests`; `ElectricalSupplyTests.OversizedRequestedTotalStillSharesAFiniteAllowanceAndFullRecipientsRequestNothing` (built level).
- Empty source offers nothing and closes no route: `Offer`, `CompiledSupplyGraph.Powered`; `DriveRequestSplitTests.AnEmptySourceOffersNothingToALaneTheTickInputsHoldOpen`.
- Store debit for any row's store payer: `CommitRowLedger`; `RowDebitTests`.
- Shaft-paid row law: `CouplingRowAssembly.ShaftPaidRow`; `ShaftPaidJetAllowanceTests`.
- Payable and inert tests: `StorePayable`.
- Substep order (verified for D9): `RowCapture.cs:81` `Resolve` (caps), the solve, `:90` `Charge`, `:93` `RecordShaftAllowances`, `:103` `CommitRowLedger`.

**Present, untested by a Run:** the store branch of `BudgetResolver.Resolve`, `ReserveShot` and `ResolveKicks` after reservations, exercised only by built tables (the eleven `#store-paid-drive-branch` cases). SD3, SD4, SD11, SD13, SD14 and SD15 are their Runs; the built cases are deleted after them.

**Missing (delivered here):** store node and drive store payer (`LedgerProvision.Assign` sets no drive `StorePayer`); payment kinds; standing draw; shaft-paid source; node-rating deletion. The ledger is untouched; the wire schema and ABI changes are this engine slice's own.

**Direct consumers that change:** the 20 packages declaring `ElectricalNodes` (run log E1); `SignalLamp`; `elements/Battery`; `BundleValidator`, `SignalBundleValidation`, `SupplyBundleValidation`, `RunControlBindings`, `BundleSchema`; `WorkshopPhysicsCompiler.ElectricalSourceFor`, `CompiledIdentityMap`, `DeclaredPhysics`, `WorkshopSupplyCompiler`, `CompiledSupplyGraph.Resolve`, `TickControlComposition.Compose`; `WorkshopGpuDevice`; wire encoders and generated bindings; the 64 element cards below.

**Open owner decisions:** none.

### Files (owned scope)

Abstractions:
- `CuriousContraptions.Abstractions/SupplyContractValues.cs`: `SupplyStoreDescriptor(Id, Store)`; `SupplySourceDescriptor(Id, Payment)` with closed `SupplySourcePayment` subtypes `SupplySourceStoreDescriptor` (today's record), `SupplySourceUnlimitedDescriptor(PowerLimit, Enable)`, `SupplySourceShaftDescriptor(Coordinate, Port, PowerLimit, MaxTorque, CutInSpeed, Efficiency, Enable)`; `SupplyStandingDrawTarget(Power)`.
- `SupplyRoutes.cs`: a `Store` node route row; a `StandingDraw` consumer route row.
- `SupplyValues.cs`: `SupplyNodeKind.Store`; `SupplyConsumerKind.StandingDraw`; `SupplyNodeDeclaration.Store`; `SupplyResolution.DriveStores`, `StandingDrawRoutes`.
- `TickControlValues.cs`: `PhysicsTickInputs.DriveStores` (store handle or −1 per slot), `StandingDrawRoutes`; `Supplied(slot)` true for a closed source or a store payer.
- `ElectricalSourceValues.cs`: `ElectricalSourcePayment {Store, Unlimited, Shaft}` on `ElectricalSourceDeclaration`, validated per kind; `StandingDrawDeclaration`, `StandingDrawBinding`; `ShaftSourceDeclaration` (coordinate, `MaxTorque`, `CutInSpeed`, η).
- `PhysicsElectricalRead.cs`: `ElectricalSourceRead` carries its payment kind and the committed `Turning` flag; `Charged` routes through the payment table.
- `ElectricalContractValues.cs`: delete `ElectricalNodeDescriptor` and `ElectricalRole`.
- `BundleServices.cs`: `ElectricalPayload(SupplyGraphDescriptor SupplyGraph)`, required and non-null (guarded); "no supply" is `Electrical = null`.
- `CuriousContraptions.Abstractions.Electrical/ElectricalContracts.cs`: delete `IElectricalElement`; `ISupplyElement` derives from `IPuzzleElementDeclaration` and is the Electrical domain marker for `BundleSchema.cs:24`, `PackageReferenceTests.cs:40`, `BundleRoundTripTests.cs:341`.
- `CompiledRuntimeContracts.cs`: `ICompiledSupplyGraph.Resolve` gains the committed energy-store read.

Engine and wire:
- `engine/gpu/SupplyRoute.cs`: store node powered state (payable test on the committed `PhysicsEnergyStoreRead`), drive store resolution, standing-draw routes; `Compose`.
- `engine/gpu/WorkshopSupplyCompiler.cs`: store and standing-draw cases; `StandingDrawBindings`, `DriveStoreBindings` (refusals above).
- `engine/gpu/WorkshopEditRejectedException.cs`: `WorkshopEditRejection.StoreRouteTarget` (C# enum only; the enum is not on the wire).
- `engine/gpu/ElectricalSourceDeclaration.cs`, `ElectricalSupply.cs`: the payment route table (offer, charged, debits).
- `engine/gpu/PhysicsGpuAbi.Electrical.cs`: payment kind at source-row offset 28; the shaft source's owed brake work at 52 and `Turning` at 56; standing-draw and shaft-source sections. Offsets are re-derived after ENGINE-ISLANDS-SLEEP's 192-byte body record lands.
- `engine/gpu/WorkshopPhysicsCompiler.cs`, `CompiledIdentityMap.cs`, `DeclaredPhysics.cs`, `WorkshopConnections.cs`.
- `schemas/workshop_wire.fbs` (source declaration `payment`, shaft and standing-draw records, supply node `store`, `ElectricalSourceRecord.payment` and `.turning`), generated C# and TS, `tools/e2e/workshop-wire.ts`, `engine/gpu/WorkshopWireFlatBuffers.Compiled.cs`.

Simulation:
- `WorkshopPhysicsEngine.Supply.cs`: standing-draw lanes (debited whole at grant); payment-kind offers; the W2 wake requests.
- `Rows/LedgerProvision.cs`: `Assign` sets a drive row's `StorePayer` from `DriveStores`.
- `Rows/BudgetResolver.cs`: reports each store whose unreserved balance fails `Delivers` after the pre-L4 reservations (W2).
- `WorkshopGpuDevice.cs`: compose with `PhysicsGpuAbi.ReadEnergyStores` of the committed world.
- G3: `Rows/CouplingRowAssembly.cs` (`ShaftPaidRow` over a source table), `Rows/RowKinds.cs` (`RowFamily.ShaftPaidRow`, `RowSourceTable.ElectricalSources`), `Rows/RowAssembler.cs`, `WorkshopPhysicsEngine.RowAirflow.cs`, `.RowCapture.cs` (record each shaft source's substep debit after `CommitRowLedger`).

Bundle and packages:
- `CuriousContraptions.Bundle/BundleValidator.cs` (node checks removed; a payload without a supply graph refused; charge bindings on non-Store sources refused), `SignalBundleValidation.cs` (oscillator keyed on its `SupplyConsumerDescriptor` bound to `SupplyInput`), `SupplyBundleValidation.cs`, `RunControlBindings.cs`, `BundleSchema.cs`.
- The 20 packages in run log E1; `elements/SignalLamp/SignalLamp.csproj` drops the Electrical reference; `elements/Battery` moves its store under `Payment`.

Tests:
- New `CuriousContraptions.tests/SupplyDemandTests.cs`, `BatteryDriveDemandTests.cs`; `MotorTests` (B1–B4); `DriveLedgerGrantTests` (SD1 source form, unchanged); LawScene (`StoreNode`, `Source(payment)`, `StandingDraw`, `ShaftSource`, a per-tick source enable for gate conditions if missing).
- Rewritten or deleted: `DriveLedgerResolutionTests`, `RowDebitTests` (the eleven cases), `BundleValidatorTests`, `SignalBundleValidatorTests`, `MechanicalProductAdmissionTests`, `BundleRoundTripTests`, `PackageReferenceTests`, `RevoluteDriveTests`, `DirectionalCompositionTests`, `ComposableSupplyRoutingTests`, `ComposableSignalNodesTests` (`:268`, payload `Nodes`), `ClutchTests` (`:1213`, graph-less payload), `ExactCapabilityControlsTests`, `SourceStoreInstanceTests`, `ElectricalSupplyTests` (node-carrying fixtures only).

Docs:
- `docs/design/multi-domain-simulation.md` §1 and §2 notes (landed at planning); `deferred-work.md` (`#store-paid-drive-branch`, `#unread-electrical-node-ratings` resolved); engine-stories-index row 7; `TODO.md`; `sprint-status.yaml`.
- **Element cards (64)** citing `ElectricalNodes`, `ElectricalRole`, `ElectricalNodeDescriptor` or `RatedVoltage`, listed with their class in [run log E5](run-logs/spec-engine-supply-drive-demand.md#e5-planning-audit-repairs). Cards of delivered packages get a one-line "resolved by ENGINE-SUPPLY-DEMAND" note at delivery; cards prescribing the deleted type for undelivered parts (for example `CAT-012-blue_receiver.md:30`) are rewritten to the supply-graph form; the four `readiness/audits/` files are historical evidence and stay unchanged. EL-199, EL-196, CAT-051, CAT-042 and EL-233 status lines are updated as well.

### Decisions

- **D1 Store on a route.** Decided 20 Dec 2026 by the coordinator under owner delegation. A `Store` supply node references one `EnergyStore` and is powered while that store passes the payable test at tick start. A drive whose closed route reaches it gets the store as `StorePayer` (B_share, no power limit). Packages with internal stores (EL-234, EL-095) declare the node in their own supply graph.
- **D2 One store per drive; store node targets.** Decided 20 Dec 2026 by the coordinator under owner delegation. A drive that can reach two store nodes is refused with `PowerInputSupplied`. A store node feeds drives and reading consumers; storage, standing-draw and continuous-work targets reachable from it are refused with `StoreRouteTarget`. *Why:* those duplicate `StorageBindings` and `StoredAirflowInput`.
- **D3 Sharing one store across kinds.** Decided 20 Dec 2026 by the coordinator under owner delegation. The existing reservation order resolves it (full shots, airflow by request, L4 rows by demand, kicks); this answers the story's airflow planning input.
- **D4 Payment kind.** Decided 20 Dec 2026 by the coordinator under owner delegation. One `SupplySourceDescriptor` with a closed payment member: Store, Unlimited, Shaft, routed by one `ElectricalSourcePayment` table. Unlimited offers P·dt and is always charged; its balance is never reduced and its committed debit records the work paid.
- **D5 Standing draw.** Decided 20 Dec 2026 by the coordinator under owner delegation. `SupplyStandingDrawTarget(Power)` (W), bound to at most one potential source; its request P·dt is one lane of that source's reservation, debited whole at grant.
- **D6 Delete node ratings.** Decided 20 Dec 2026 by the coordinator under owner delegation. `ElectricalNodeDescriptor`, `ElectricalRole`, `IElectricalElement` and `ElectricalPayload.Nodes` are deleted; `ISupplyElement` is the domain marker; `SignalLamp`, the only node-only package, loses its Electrical domain. `ElectricalPayload.SupplyGraph` is required. *Why:* ratings as drains would change delivered lessons.
- **D7 Can accept nothing.** Decided 20 Dec 2026 by the coordinator under owner delegation. The storage headroom clamp is the rule: request 0. ENGINE-THERMAL adds its target to the same formula.
- **D8 Work target.** Decided 20 Dec 2026 by the coordinator under owner delegation. The electrically fed airflow lane is today's only cross-domain work target (SD12).
- **D9 Shaft-paid source (previous-substep design).** Decided 20 Dec 2026 by the coordinator under owner delegation. No energy is stored for loads. Offer at L2T = min(η·τ_max·|ω|, P_rated)·dt − η·O from the committed coordinate speed, 0 below `CutInSpeed`, O the owed brake work below; powered while enabled and the committed `Turning` flag (|ω| ≥ `CutInSpeed`, written at L8) is set. The owed work O (source-state offset 52) gains each substep's debit ÷ η (grant-time debits counted 1/N per substep) after the solve; in the next substep the row brakes the shaft by bound min(τ_max, O/(h·|ω|))·h, the airflow row's law, and what it absorbs leaves O, so a capped brake carries its remainder. O is dropped only when the shaft falls below `CutInSpeed`. Bound: delivery not backed by absorption is at most η·O, at most one substep's offer plus one tick's capped shortfall. Same-substep sizing is impossible (debits follow the solve, `RowCapture.cs:81` → `:90`); sizing by grants would brake for holding drives. The offer follows EL-233 (`power_limit` limits delivered power); see run log E5–E6.
- **D10 Supplied and wakes.** Decided 20 Dec 2026 by the coordinator under owner delegation. One rule per cause. A store whose own balance fails the payable test un-powers its node, `Supplied(slot)` turns false and ENGINE-ISLANDS-SLEEP's supply-change wake fires (W1). A store whose balance passes the payable test but whose unreserved balance after a substep's pre-L4 reservations fails it requests `WakeCause.DriveCommand` for every drive whose `DriveStores` entry names it (W2): only a reservation-caused failure.
- **D11 SD2's power rating.** Decided 20 Dec 2026 by the coordinator under owner delegation. `MaxPower` stays required; SD2 declares 10⁶ W, so its rating min(100 N, 10⁶ W ÷ 1 m/s)·(1 + 10⁻⁴) m/s is the stated 100.01 W and its power term never binds.
- **D12 Presentation charge reads.** Decided 20 Dec 2026 by the coordinator under owner delegation. A charge binding (threshold or stored fraction, `WorkshopDeclaredPresentation.QuerySource`) on an Unlimited or Shaft source is refused at bundle validation; `CommittedSupply` reads `Available` for every kind. *Why:* simpler than inventing a charge for sources without a balance.

<a id="supply-demand-overlap"></a>
### Concurrency and overlap

- **ENGINE-ISLANDS-SLEEP (lane `tqc-b`, publishes first).** Shared files: `WorkshopPhysicsEngine.Supply.cs`, `WorkshopPhysicsEngine.cs`, `.RowAirflow.cs`, `.RowCapture.cs`, `Rows/RowAssembler.cs`, `Rows/RowTable.cs` (read only), `ServoCommands` (read only), `PhysicsGpuAbi*` offsets. `IslandSleep.cs` is not edited: W1 uses their `Supplied`-keyed wake; W2 calls their `WakeRequests` with `WakeCause.DriveCommand`.
- **ENGINE-SENSOR-VOLUMES (lane `basketball-seam-flush`).** Shared: `schemas/workshop_wire.fbs` and generated code, `PhysicsGpuAbi*`, `WorkshopPhysicsEngine.cs`, `BundleValidator.cs`, `SignalBundleValidation.cs`, `WorkshopPhysicsCompiler.cs`, `WorkshopGpuDevice.cs`, `RuntimeSources.props`, tracking docs. Different tables; merge at the token.
- **ENGINE-ONE-WAY-INSTALL:** planning only; no overlap.
- **Replan trigger:** islands-sleep publishes a wake not keyed on `Supplied`, or a `WakeRequests` surface other than its contract's.

## Tasks & Acceptance

**Execution groups:**
1. **G1 Declarations and supply graph.** D1–D2, D4–D6, D12; tick inputs, wire, ABI. Tests: ND1, ND2, U1, R1.
2. **G2 Store-paid drives.** `Assign`, `Supplied`, the W2 producer; SD1–SD7, SD11, SD13–SD15, W1, W2; then delete the eleven built cases.
3. **G3 Shaft-paid source.** D9; SD9; airflow shaft tests unchanged.
4. **G4 Standing draws, closure, records.** SD8, SD10, SD12, EL-199 B1–B4, EL-196 B5–B7, re-qualification, the 64 cards, deferred-work, index, TODO; then the symbol check (Verification).

**Pre-authorised split:** G1+G2+G4 | G3, if G3 meets a finding one repair round cannot clear. The split candidate has no `SupplySourceShaftDescriptor`, no `ElectricalSourcePayment.Shaft`, no shaft wire payment value and no shaft ABI fields (no placeholder).

**Acceptance** (story rows SD1–SD10 in story order; the holding row keeps [`supply-demand-holding-drive`](../planning-artifacts/epics.md#supply-demand-holding-drive); oracles in run log E3 and E5):
- **SD1** cadence: the source-store form is `DriveLedgerGrantTests`' cadence theories. Store-node form, own rig: a rotor (0.1 kg·m², 20 N·m cap, target 10 rad/s) on a 0.5 J store node at 60/120/240 Hz. At 1/60 s, the tick boundary every cadence shares, its spin agrees across the three cadences within 1 % and matches the ledger recursion's value (about 2.6 rad/s, run log E6) within 2 %; by 0.1 s the store fails the payable test and the rotor's energy lies in [0.43, 0.50] J (spin about 3.0 rad/s; 3.16 rad/s is the charge-free ideal). Defect: a share released per tick, B/N, gives 0.50 rad/s at 60 Hz and 0.98 rad/s at 120 Hz at 1/60 s.
- **SD2** drive and charging share a 120 W source 100.01 : 100 (box 0.60 m/s, store 6.0 J), as the story states, the drive's `MaxPower` 10⁶ W (D11).
- **SD3** drive and kick on one store (kick from 7.9998 J, 2.90 m/s; dust share admits no kick), as the story states.
- **SD4** [holding drive](../planning-artifacts/epics.md#supply-demand-holding-drive): 1 J kept exactly for 2 s; 0 J and 2⁻²⁰ J drop 1.23 m; capacities 0 and 2⁻¹³² refused, 2⁻²⁰ and 2⁻¹³¹ served; 10 s shared with a launcher, then `Fired`.
- **SD5** can accept nothing: a 120 W, 10 J source charging a full 1 J launcher store (charging 200 W) is debited exactly 0 over 1 s (defect: 1 J per tick, empty by 0.09 s); after the launcher fires the next tick's debit is positive.
- **SD6** two drives on one 1 J, 120 W source lose supply on the same tick and spin down with no further debit; an unlimited source keeps both at speed for 10 s, balance unchanged, debit positive; Reset restores the authored balance.
- **SD7** a source's grant counts only while its own store is payable: 2⁻²⁰ J drops 1.23 m ± 2 % in 0.5 s; 1 J holds within 0.5 mm for 2 s.
- **SD8** a 10 W standing draw on a 1 J, 120 W source leaves 0.5 J ± 2 % at 0.05 s and reads unpowered within one tick of the empty test; control, a no-target consumer leaves exactly 1 J for 1 s while reading powered.
- **SD9** shaft source, η 0.8, `MaxTorque` 10 N·m, `CutInSpeed` 1 rad/s, 60 W (EL-233 values):
  - (a) flywheel 1 kg·m² at 20 rad/s charging an empty 100 J store at 100 W: over 1 s, gain ÷ flywheel loss in [0.72, 0.89] and gain ≤ 0.8 × loss + 0.15 J, one substep's 0.125 J owed plus margin (defects: no η 1.0, η twice 0.64);
  - (b) below rated: 100 kg·m² at 6 rad/s, a 30 W standing draw: 30 J delivered ± 2 % and a flywheel loss of 37.5 J ± 2 % in 1 s (defects in the brake: no η 30 J, η applied twice 46.9 J);
  - (c) cut-in: 1000 kg·m² at 0.95 rad/s delivers 0 and reads unpowered; at 1.05 rad/s with a 5 W draw it delivers 5 J ± 2 % in 1 s;
  - (d) a shaft braked to rest by a travel stop stops charging within one tick plus one substep (defect: a crank battery keeps charging);
  - (e) no load, and a holding drive held within 0.5 mm for 2 s: the flywheel keeps ≥ 99 % of 20 rad/s (defect: braking by grant, about 50 %);
  - (f) capped brake while decelerating: 0.5 kg·m² at 7.5 rad/s charging at 100 W, so the brake sits at τ_max as the shaft slows; once the shaft falls below cut-in, gain ≤ 0.8 × flywheel loss + 0.06 J (defect: a capped remainder dropped instead of carried, about 0.2–0.3 J of delivery with no absorbed work, run log E6).
- **SD10** 5 W and 20 W draws each alone on a 10 J source drain 1 J and 4 J in 0.2 s, both on one 5 J, each ± 2 % (defect: rates unread, both alike).
- **SD11** (carried) a drive on a 48 W lane and a store node, 10 kg box, F 100 N, 2 m/s: first-tick speed through `LawWorld.Step` is 0.0200 m/s (lane alone, empty store), 0.0833 m/s (store alone, both ample). With a 0.80 J store shared with a store-only drive, the wants (0.417 J and 0.317 J, sum 0.733 J) stay covered for the whole first tick, so both boxes gain the effort-capped 0.0833 m/s ± 1 % in both declaration orders (defects: a want ignoring the lane makes the sum 0.833 J, the store short and split by demand, the store-only box about 0.078 m/s; an order split starves one row).
- **SD12** an electrically fed jet's source debit equals the energy it took, never above its grant.
- **SD13** (carried) two store-node drives, 100 N and 50 N, target 1 m/s, 1 kg boxes, on a full 0.03 J store: when it is spent their speeds stand 2.0 : 1 ± 10 % (defect: an equal split, 1 : 1).
- **SD14** (carried) a launcher's full shot precedes a moving store-node drive (1 m/s, gate condition enabled on the request tick; the harness admits the launch request in the first substep of the tick in which the gate closes): the request reads `Fired` and its box leaves at the full-shot speed ± 1 % (defect: the drive spends the charge first, `Uncharged`); control, request withheld, the drive accelerates its box.
- **SD15** (carried; SD1's full payment) a moving store-node drive (20 N, 1 m/s, 10 kg) on a 10 J store: at 0.5 s the store has fallen by the committed drive work, 5.0 J ± 0.1 J (defects: no debit, 0 J; debit of reserved shares, 10 J).
- **W1** two islands on one store node, no jet, kick or launcher on it: a moving drive spends the store at L4 while the holding load's island sleeps; when the store's own balance fails the payable test the load wakes and falls more than 0.2 m within 0.25 s. No reservation precedes L4 on that store, so W2's condition never holds and only the `Supplied` wake can fire.
- **W2** SD4's holding rig, island asleep, with a jet on the store whose per-substep request exceeds its balance enabled during Run: the store's balance still passes the payable test, its unreserved balance fails it, and the load falls more than 0.2 m by 0.25 s.
- **R1** refusals: a drive reaching two store nodes (`PowerInputSupplied`); a store node reaching a storage, a standing-draw and a continuous-work target (`StoreRouteTarget` each); a charge binding on an Unlimited source (`BundleError`).
- **ND1** one refusing boundary per input: in code, `ElectricalPayload` with a null `SupplyGraph` cannot be constructed (required, guarded); a serialized bundle whose electrical payload lacks the graph is refused at the bundle decode boundary with a typed refusal. The test covers the serialized path. **ND2** an oscillator whose supply consumer is not bound to `SupplyInput` is refused.
- **U1** an undefined payment kind on the wire, and an Unlimited declaration carrying store parameters, are refused.
- **EL-199 B1–B4** and **EL-196 B5–B7** as their cards state.
- **Re-qualification:** `PoweredGateTests.DeclaredDirectGraphFollowsOnlyItsSource`, `TwoDirectCircuitsFollowTheirOwnSources`, `DeclaredPlateContactRequiresBothSupplyAndCommittedClosure`, and `MotorTests.ASuppliedMotorAtSpeedZeroStaysAtRestWithNoWork`, `ASuppliedMotorThatWinsLiftsItsRopeHungLoadAndChargesOnlyWhatItLifts` pass unchanged.

## Spec Change Log

1. 20 December 2026: created at `20a1f40f` (run log E1–E3).
2. 20 December 2026: closing advisor check (run log E4).
3. 20 December 2026: planning audit F1–F15 answered; D9 redesigned (previous-substep braking); D12 added; SD13–SD15, R1 added; W1 rebuilt; status back to draft (run log E5).
4. 20 December 2026: re-audit of `dff2ef67`, seven findings: SD11 re-derived for the demand split; D9 carries the capped remainder (owed brake work) and its bound corrected; SD1 at 1/60 s; SD9 (b) asserts the flywheel loss, (f) added; W2 limited to reservation-caused failures; no wire value for the rejection; ND1 one boundary per input; SD14 harness pinned (run log E6).

## Review Triage Log

- Planning audit, 20 December 2026: 15 findings (F1 high; F2–F4, F9 by the D9 redesign; F5–F8 medium; F10–F15 low), all accepted and repaired in this revision; mapping in run log E5.
- Planning re-audit of `dff2ef67`, 20 December 2026: 7 findings (1 high, 4 medium, 2 low), all accepted and repaired; run log E6.

## Design Notes

**Element-free answers.**
- *Behaviour:* sources, stores and consumers pay rows and lanes by reachability; no element is named.
- *Reusable:* any package declares a store node, payment kind or standing draw as data.
- *Declared:* package supply graphs and parameters; enums at every boundary.
- *Execution:* L2T grants and routes; L4 unchanged; L8 records shaft debits and `Turning`.
- *Ownership:* the supply graph owns routes; the ledger owns payment; packages own data.
- *Generality:* one payment table, one coordinate-paid row law, one reservation.
- *Deleted:* node ratings, `IElectricalElement`, the eleven built cases.
- *Uncertain:* the one-substep brake latency (D9); unbacked delivery is bounded by η times the owed brake work.

**Deletes:** `ElectricalNodeDescriptor`, `ElectricalRole`, `IElectricalElement`, `ElectricalPayload.Nodes`, the `BundleValidator` node checks, the `Role == Consumer` oscillator key, `RowFamily.ShaftPaidAirflowRow` (renamed in place), and the eleven built cases (`DriveLedgerResolutionTests` ×4 → SD13, SD14; `RowDebitTests` ×7 → SD15, SD11) once their Runs pass.

**Risks:**
- G3 generalises a published row; the airflow shaft tests must pass unchanged.
- Changing `Resolve` touches every supply test helper.
- A store node at the payable boundary may flicker; the payable test stays the one rule.
- The 20-package and 64-card edits are wide; the bundle tests and the symbol check prove them.

## Verification

- `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403 dotnet build CuriousContraptions.tests` (incremental), then scoped `dotnet test --no-build --no-restore --filter FullyQualifiedName~SupplyDemandTests` during work.
- One full local solution round at the end: zero failures, `Skipped: 0`; normal hooks.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`
- Symbol check, empty except lines carrying "resolved by ENGINE-SUPPLY-DEMAND": `rg -n "ElectricalNodes|ElectricalRole|ElectricalNodeDescriptor|RatedVoltage|IElectricalElement" -g '!docs/planning/elements/readiness/audits/**' -g '!_bmad-output/**' -g '!**/obj/**' .`

### Acceptance-to-test table

| Row | Test |
| --- | --- |
| SD1 | `DriveLedgerGrantTests` cadence theories (source form); `SupplyDemandTests.AStoreNodeDriveSpendsItsStoreAlikeAtEveryCadence` |
| SD2 | `SupplyDemandTests.ADriveAndStoreChargingShareOneSourceByTheirRequests` |
| SD3 | `SupplyDemandTests.ADriveAndAKickOnOneStoreReserveTheDrivesShareFirst` |
| SD4 | `SupplyDemandTests.AHoldingDriveHasARowOnlyWhileItsStoreDelivers`; `AHoldingDriveNeverDrainsALauncherStoreItShares` |
| SD5 | `SupplyDemandTests.AFullStoreRequestsNothingAndResumesWhenItsLauncherDrainsIt` |
| SD6 | `SupplyDemandTests.AnEmptySourceStopsBothDrivesTogetherAndAnUnlimitedOneNeverDrains` |
| SD7 | `SupplyDemandTests.ASourcesGrantCountsOnlyWhileItsOwnStoreIsPayable` |
| SD8 | `SupplyDemandTests.AStandingDrawDrainsItsSourceAndAnUntargetedConsumerDrainsNothing` |
| SD9 | `SupplyDemandTests.AShaftPaidSourceDeliversAtMostItsEfficiencyTimesTheWorkItAbsorbed` (theory a–f) |
| SD10 | `SupplyDemandTests.TwoDifferentlyRatedStandingDrawsDrainAtTheirRates` |
| SD11 | `SupplyDemandTests.ADriveOnALaneAndAStoreSpendsThemAsOnePayerSet` |
| SD12 | `SupplyDemandTests.AnElectricallyFedJetIsDebitedWhatItTookWithinItsGrant` |
| SD13 | `SupplyDemandTests.TwoStoreDrivesSplitAScarceStoreByDemand` |
| SD14 | `SupplyDemandTests.ALaunchersFullShotPrecedesAMovingStoreDrive` |
| SD15 | `SupplyDemandTests.AMovingStoreDrivesStoreFallsByItsCommittedWork` |
| W1 | `SupplyDemandTests.ASleepingHeldLoadWakesWhenItsStoreNodeFailsThePayableTest` |
| W2 | `SupplyDemandTests.ASleepingHeldLoadWakesWhenAJetReservesItsStoresBalance` |
| R1 | `SupplyDemandTests.AmbiguousStoresAndStoreRouteTargetsAreRefused`; `BundleValidatorTests.AChargeBindingOnAnUnlimitedSourceIsRefused` |
| ND1, ND2 | `BundleRoundTripTests.ASerializedElectricalPayloadWithoutASupplyGraphIsRefusedAtDecode`; `SignalBundleValidatorTests.AnOscillatorWithoutABoundSupplyConsumerIsRefused` |
| U1 | `SupplyDemandTests.AnUndefinedPaymentKindOrAnUnlimitedSourceWithAStoreIsRefused` |
| EL-199 B1–B4 | `MotorTests.TheBatteryPaysExactlyTheMotorsCommittedDriveWork`, `AStalledMotorDrawsOnlyItsStallCharge`, `ADepletedBatteryStopsDrivingAndTheRotorSpinsDown`, extended `ResetRestoresTheAuthoredRotorAndZeroesTheDriveStateAndLamp` and `ASavedMotorLoadsWithItsSpeedTorquePoseAndWireAndSpinsAtItsSavedSpeed` |
| EL-196 B5–B7 | `BatteryDriveDemandTests.ASmallBatterySpentByItsMotorStopsItAndNeverRestartsIt`, `AnEmptyBatteryNeverOperatesAMotor`, `TwoMotorsShareOnePowerLimitAndNeverSpendMoreThanTheStore` |

---
title: 'Supply granted per tick and shared across consumers and routes (ENGINE-SUPPLY-DEMAND)'
type: 'feature'
created: '2026-12-20'
status: 'done'
baseline_revision: 'planning: 20a1f40f (origin/main); G1: ddfa28bb (coordinator dispatch, before ENGINE-ISLANDS-SLEEP publishes); G2 and G4: published main once it contains ENGINE-ISLANDS-SLEEP, merged once at the publish token'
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
- **Planning audit (20 December 2026):** failed with 15 findings F1–F15, all accepted by the coordinator; this revision answers each ([run log E5](run-logs/spec-engine-supply-drive-demand.md#e5-planning-audit-repairs)). Re-audits of `dff2ef67` and `0ddab889` followed ([run log E6](run-logs/spec-engine-supply-drive-demand.md#e6-planning-re-audit-repairs), [E7](run-logs/spec-engine-supply-drive-demand.md#e7-third-re-audit-split)). The planning audit passed on `134ec1d2` and the contract is `ready-for-dev` ([run log E9](run-logs/spec-engine-supply-drive-demand.md#e9-ready-for-dev)).
- **Decisions** are in the Code Map. Each records "Decided 20 Dec 2026 by the coordinator under owner delegation" (owner delegation of engine design, 3 December 2026; game intent: every stored joule is spent once and every supplied part visibly stops when its supply is spent).
- **Owner items:** none. No scope cut or gate waiver. After the third re-audit the shaft-paid source (G3) moved to ENGINE-SUPPLY-SHAFT-SOURCE under the pre-authorised split (Decided 20 Dec 2026 by the coordinator under owner delegation; sequencing, not a cut; Tasks).
- **Sequencing:** implementation starts from published main after ENGINE-ISLANDS-SLEEP lands ([overlap](#supply-demand-overlap)). One merge of main, at the publish token.

<intent-contract>

## Intent

**Problem:** ENGINE-ROW-KERNEL built the drive ledger, but only power-rated electrical sources reach it. A drive cannot be paid by an energy store on its route (the store branch of `BudgetResolver.Resolve` is reached by no Run, `deferred-work.md#store-paid-drive-branch`); no unlimited source or standing draw exists; and the electrical node ratings (`RatedVoltage`, `Resistance`, `Capacitance`, `MaxPower`) are checked finite and read by nothing (`deferred-work.md#unread-electrical-node-ratings`). The story's *Present today* paragraph predates ENGINE-ROW-KERNEL and is stale.

**Approach:** Extend where the ledger's grants come from, never the ledger:
- a **Store supply node** puts an `EnergyStore` on a route; a drive whose closed route reaches it gets that store as its row's store payer;
- a **source payment kind** (Store, Unlimited) on the one supply source, routed by one table;
- a **standing-draw consumer target**, one more lane on its source's reservation;
- the node ratings are **deleted**.

## Boundaries & Constraints

**Always:**
- The drive ledger, reservation order, cap and charge rule stay ENGINE-ROW-KERNEL's ([Multi-Domain §1](../../docs/design/multi-domain-simulation.md#drive-ledger)); this slice only supplies payers.
- Every new grant is power × dt at L2T at every cadence; a store node offers its balance share, not a per-tick grant.
- Closed sets are enums routed by tables (payment kind, node kind, consumer kind); undefined raw values are refused at decode; refusals use the existing closed sets (`WorkshopEditRejection`, `SupplyTopologyRefusal`, `BundleError`).
- Tests run the real compiled simulation through `LawScene` or packages and assert relations; each tolerance names the defect it excludes ([failure notes](../../docs/testing-guidance.md#failure-notes)).

**Never:**
- A second allocator, a per-element branch, a duplicate "store source", or a fallback keeping node ratings readable.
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
| Charge binding (threshold or fraction) on an Unlimited source | Refused at bundle validation (`BundleError`) |

</intent-contract>

## Code Map

Symbols are cited at `20a1f40f`; line numbers in the story are stale and are not used.

### Capability probe

**Present and exercised:**
- Drive lanes and their split: `WorkshopPhysicsEngine.Supply.GrantTickSupply`, `DriveRequest.Split`; `DriveRequestSplitTests`, `DriveLedgerGrantTests`.
- Storage lanes with a headroom clamp: `CollectStorageRequests`; `ElectricalSupplyTests.OversizedRequestedTotalStillSharesAFiniteAllowanceAndFullRecipientsRequestNothing` (built level).
- Empty source offers nothing and closes no route: `Offer`, `CompiledSupplyGraph.Powered`; `DriveRequestSplitTests.AnEmptySourceOffersNothingToALaneTheTickInputsHoldOpen`.
- Store debit for any row's store payer: `CommitRowLedger`; `RowDebitTests`.
- Payable and inert tests: `StorePayable`.
- Substep order: `RowCapture.cs:81` `Resolve` (caps), the solve, `:90` `Charge`, `:93` `RecordShaftAllowances`, `:103` `CommitRowLedger`.

**Present, untested by a Run:** the store branch of `BudgetResolver.Resolve`, `ReserveShot` and `ResolveKicks` after reservations, exercised only by built tables (the eleven `#store-paid-drive-branch` cases). SD3, SD4, SD11, SD13, SD14 and SD15 are their Runs; the built cases are deleted after them.

**Missing (delivered here):** store node and drive store payer (`LedgerProvision.Assign` sets no drive `StorePayer`); payment kinds; standing draw; node-rating deletion. The ledger is untouched; the wire schema and ABI changes are this engine slice's own.

**Direct consumers that change:** the 20 packages declaring `ElectricalNodes` (run log E1); `SignalLamp`; `elements/Battery`; `BundleValidator`, `SignalBundleValidation`, `SupplyBundleValidation`, `RunControlBindings`, `BundleSchema`; `WorkshopPhysicsCompiler.ElectricalSourceFor`, `CompiledIdentityMap`, `DeclaredPhysics`, `WorkshopSupplyCompiler`, `CompiledSupplyGraph.Resolve`, `TickControlComposition.Compose`; `WorkshopGpuDevice`; wire encoders and generated bindings; the 64 element cards below.

**Open owner decisions:** none.

### Files (owned scope)

Abstractions:
- `CuriousContraptions.Abstractions/SupplyContractValues.cs`: `SupplyStoreDescriptor(Id, Store)`; `SupplySourceDescriptor(Id, Payment)` with closed `SupplySourcePayment` subtypes `SupplySourceStoreDescriptor` (today's record) and `SupplySourceUnlimitedDescriptor(PowerLimit, Enable)`; `SupplyStandingDrawTarget(Power)`.
- `SupplyRoutes.cs`: a `Store` node route row; a `StandingDraw` consumer route row.
- `SupplyValues.cs`: `SupplyNodeKind.Store`; `SupplyConsumerKind.StandingDraw`; `SupplyNodeDeclaration.Store`; `SupplyResolution.DriveStores`, `StandingDrawRoutes`.
- `TickControlValues.cs`: `PhysicsTickInputs.DriveStores` (store handle or −1 per slot), `StandingDrawRoutes`; `Supplied(slot)` true for a closed source or a store payer.
- `ElectricalSourceValues.cs`: `ElectricalSourcePayment {Store, Unlimited}` on `ElectricalSourceDeclaration`, validated per kind; `StandingDrawDeclaration`, `StandingDrawBinding`.
- `PhysicsElectricalRead.cs`: `ElectricalSourceRead` carries its payment kind; `Charged` routes through the payment table.
- `ElectricalContractValues.cs`: delete `ElectricalNodeDescriptor` and `ElectricalRole`.
- `BundleServices.cs`: `ElectricalPayload(SupplyGraphDescriptor SupplyGraph)`, required and non-null (guarded); "no supply" is `Electrical = null`.
- `CuriousContraptions.Abstractions.Electrical/ElectricalContracts.cs`: delete `IElectricalElement`; `ISupplyElement` derives from `IPuzzleElementDeclaration` and is the Electrical domain marker for `BundleSchema.cs:24`, `PackageReferenceTests.cs:40`, `BundleRoundTripTests.cs:341`.
- `CompiledRuntimeContracts.cs`: `ICompiledSupplyGraph.Resolve` gains the committed energy-store read.
- `SupplyServices.cs`: `SupplyTopologyRefusal` gains `DriveStores`, `StoreRouteTarget` and `StandingDrawSource` (review repairs, run log E13–E14).

Engine and wire:
- `engine/gpu/SupplyRoute.cs`: store node powered state (payable test on the committed `PhysicsEnergyStoreRead`), drive store resolution, standing-draw routes; `Compose`. D2's refusals run in `SupplyTopology`, which the editor, the compiler and `CompiledSupplyGraph` (every admitted scene, the wire decode included) all build, as typed `SupplyTopologyRefusal`s; `CompiledSupplyGraph` also refuses, typed `StandingDrawSource`, a standing draw whose bound source is not the one source its route reaches (D5; the compiler derives the binding, admission validates it; run log E13–E14).
- `engine/gpu/WorkshopSupplyCompiler.cs`: store and standing-draw cases; `StandingDrawBindings`. It maps D2's topology refusals to the edit rejections below for the editor (`WorkshopConnections`) and the compiler.
- `engine/gpu/WorkshopEditRejectedException.cs`: `WorkshopEditRejection.StoreRouteTarget` (C# enum only; the enum is not on the wire).
- `CuriousContraptions.Abstractions/ElectricalSourceValues.cs`: the payment route table `ElectricalSourcePayments` (holds a balance, charged, offer, paid), beside the declaration it validates (G1).
- `engine/gpu/PhysicsGpuAbi.Electrical.cs`: payment kind at source-row offset 28; a standing-draw section. Offsets are re-derived after ENGINE-ISLANDS-SLEEP's 192-byte body record lands.
- `engine/gpu/WorkshopPhysicsCompiler.cs`, `CompiledIdentityMap.cs`, `DeclaredPhysics.cs`, `WorkshopConnections.cs`.
- `schemas/workshop_wire.fbs` (source declaration `payment`, standing-draw record, supply node `store`, `ElectricalSourceRecord.payment`), generated C# and TS, `tools/e2e/workshop-wire.ts`, `engine/gpu/WorkshopWireFlatBuffers.Compiled.cs`.

Simulation:
- `WorkshopPhysicsEngine.Supply.cs`: standing-draw lanes (debited whole at grant); payment-kind offers; each store-node drive's store payer handed to `LedgerProvision` (G2).
- `WorkshopPhysicsEngine.EnergyAccounting.cs`, `.RowLedger.cs`: a source debit goes through its payment route, so an Unlimited source records the work it paid and never reduces its balance (G1).
- `Rows/LedgerProvision.cs`: `Assign` sets a drive row's `StorePayer` from `DriveStores`.
- `Rows/BudgetResolver.cs`: unchanged; its store branch now runs (G2). No W2 report or hand-off (D10 as amended).
- `WorkshopGpuDevice.cs`: compose with `PhysicsGpuAbi.ReadEnergyStores` of the committed world (G1; `DriveStores` is composed and validated in G1 and read by `Assign` in G2).

Bundle and packages:
- `CuriousContraptions.Bundle/BundleValidator.cs` (node checks removed; a payload without a supply graph refused; charge bindings on non-Store sources refused), `SignalBundleValidation.cs` (oscillator keyed on its `SupplyConsumerDescriptor` bound to `SupplyInput`), `SupplyBundleValidation.cs`, `RunControlBindings.cs`, `BundleSchema.cs`.
- The 20 packages in run log E1; `elements/SignalLamp/SignalLamp.csproj` drops the Electrical reference; `elements/Battery` moves its store under `Payment`.

Tests:
- New `CuriousContraptions.tests/SupplyDemandTests.cs` (with its `.Holding`, `.Stores` and `.Sharing` parts), `MotorTests.Battery.cs` (B1–B3 and the nested `BatteryDriveDemandTests`, B5–B7); `MotorTests` (B1–B4); `DriveLedgerGrantTests` (SD1 source form, unchanged); LawScene (`StoreNode`, `Source(payment)`, `StandingDraw`, a per-tick source enable for gate conditions if missing).
- Rewritten or deleted: `DriveLedgerResolutionTests`, `RowDebitTests` (the eleven cases), `BundleValidatorTests`, `SignalBundleValidatorTests`, `MechanicalProductAdmissionTests`, `BundleRoundTripTests`, `PackageReferenceTests`, `RevoluteDriveTests`, `DirectionalCompositionTests`, `ComposableSupplyRoutingTests`, `ComposableSignalNodesTests` (`:268`, payload `Nodes`), `ClutchTests` (`:1213`, graph-less payload), `ExactCapabilityControlsTests`, `SourceStoreInstanceTests`, `ElectricalSupplyTests` (node-carrying fixtures only).

Docs:
- `docs/design/multi-domain-simulation.md` §1 and §2 notes (landed at planning); `deferred-work.md` (`#store-paid-drive-branch`, `#unread-electrical-node-ratings` resolved); engine-stories-index row 7; `TODO.md`; `sprint-status.yaml`.
- **Element cards (90):** 64 citing `ElectricalNodes`, `ElectricalRole`, `ElectricalNodeDescriptor` or `RatedVoltage`, and 26 stating node ratings in prose, including `EL-233-generator.md:23` ("Electrical node: rated 12 V, as every part"), which is rewritten here with no rating because D6 deletes node ratings in this slice. Both groups are listed with their class in [run log E5](run-logs/spec-engine-supply-drive-demand.md#e5-planning-audit-repairs). Cards of delivered packages get a one-line "resolved by ENGINE-SUPPLY-DEMAND" note at delivery; cards prescribing the deleted type or ratings for undelivered parts (for example `CAT-012-blue_receiver.md:30`) are rewritten to the supply-graph form; the four `readiness/audits/` files are historical evidence and stay unchanged. EL-199, EL-196, CAT-051 and CAT-042 status lines are updated as well.

### Decisions

- **D1 Store on a route.** Decided 20 Dec 2026 by the coordinator under owner delegation. A `Store` supply node references one `EnergyStore` and is powered while that store passes the payable test at tick start. A drive whose closed route reaches it gets the store as `StorePayer` (B_share, no power limit). Packages with internal stores (EL-234, EL-095) declare the node in their own supply graph.
- **D2 One store per drive; store node targets.** Decided 20 Dec 2026 by the coordinator under owner delegation. A drive that can reach two store nodes is refused with `PowerInputSupplied`. A store node feeds drives and reading consumers; storage, standing-draw and continuous-work targets reachable from it are refused with `StoreRouteTarget`. *Why:* those duplicate `StorageBindings` and `StoredAirflowInput`.
- **D3 Sharing one store across kinds.** Decided 20 Dec 2026 by the coordinator under owner delegation. The existing reservation order resolves it (full shots, airflow by request, L4 rows by demand, kicks); this answers the story's airflow planning input.
- **D4 Payment kind.** Decided 20 Dec 2026 by the coordinator under owner delegation. One `SupplySourceDescriptor` with a closed payment member: Store or Unlimited, routed by one `ElectricalSourcePayment` table. Unlimited offers P·dt and is always charged; its balance is never reduced and its committed debit records the work paid. A shaft payment kind is ENGINE-SUPPLY-SHAFT-SOURCE's; no value or slot is reserved for it here.
- **D5 Standing draw.** Decided 20 Dec 2026 by the coordinator under owner delegation. `SupplyStandingDrawTarget(Power)` (W), bound to at most one potential source; its request P·dt is one lane of that source's reservation, debited whole at grant.
- **D6 Delete node ratings.** Decided 20 Dec 2026 by the coordinator under owner delegation. `ElectricalNodeDescriptor`, `ElectricalRole`, `IElectricalElement` and `ElectricalPayload.Nodes` are deleted; `ISupplyElement` is the domain marker; `SignalLamp`, the only node-only package, loses its Electrical domain. `ElectricalPayload.SupplyGraph` is required. *Why:* ratings as drains would change delivered lessons.
- **D7 Can accept nothing.** Decided 20 Dec 2026 by the coordinator under owner delegation. The storage headroom clamp is the rule: request 0. ENGINE-THERMAL adds its target to the same formula.
- **D8 Work target.** Decided 20 Dec 2026 by the coordinator under owner delegation. The electrically fed airflow lane is today's only cross-domain work target (SD12).
- **D9** moved to ENGINE-SUPPLY-SHAFT-SOURCE with the split (Tasks); this contract has no shaft-paid source.
- **D10 Supplied and wakes.** Decided 20 Dec 2026 by the coordinator under owner delegation; amended 21 Dec 2026 at G2 (run log E12; flagged to the coordinator). One rule for every cause: the published row rule of ENGINE-ISLANDS-SLEEP (`SleepRowWatch`). A drive's store payer is a row value, compared with its payable count (the store payer and the consumers passing the payable test at the substep's start), so a store whose own balance fails the payable test wakes its drives' islands at the next substep, and from the next tick its node is unpowered, `Supplied(slot)` is false and the row is gone (W1; `LedgerProvision.Assign` runs before `SleepRowWatch.Compare`). No typed producer is added for a reservation-caused shortfall. Airflow and capture reservations on a store are debited in full at L8 in the same substep (an airflow source's receiver work, `ReserveOtherReceivers` and `DebitAirflowReceivers`; a capture reaction's part, `ApplyCaptureReaction`). A full shot reserves the whole balance only for the substep it is admitted, and only its work is charged. Every reservation is cleared at the next substep's `Open`. So a reservation-caused shortfall lasts at most one substep: a store that L8 left under the payable test wakes the load through the next substep's payable count (W2), and a store the reservation only held pays again. A balance a reservation holds for one substep moves an awake held load by at most ½g·h² ≈ 21 µm, inside the 0.5 mm Joint Rest Error bound. A producer would be a second wake path for the same behaviour.
- **D11 SD2's power rating.** Decided 20 Dec 2026 by the coordinator under owner delegation. `MaxPower` stays required; SD2 declares 10⁶ W, so its rating min(100 N, 10⁶ W ÷ 1 m/s)·(1 + 10⁻⁴) m/s is the stated 100.01 W and its power term never binds.
- **D12 Presentation charge reads.** Decided 20 Dec 2026 by the coordinator under owner delegation. A charge binding (threshold or stored fraction, `WorkshopDeclaredPresentation.QuerySource`) on an Unlimited source is refused at bundle validation; `CommittedSupply` reads `Available` for every kind. *Why:* simpler than inventing a charge for sources without a balance.

<a id="supply-demand-overlap"></a>
### Concurrency and overlap

- **ENGINE-ISLANDS-SLEEP (lane `tqc-b`, published `f28772b1`).** Shared files: `WorkshopPhysicsEngine.Supply.cs`, `WorkshopPhysicsEngine.cs`, `Rows/RowTable.cs` (read only), `ServoCommands` (read only), `PhysicsGpuAbi*` offsets. `IslandSleep.cs` and `SleepRowWatch.cs` are not edited: W1 and W2 both wake through the row rule's payable count (D10 as amended).
- **ENGINE-SENSOR-VOLUMES (lane `basketball-seam-flush`).** Shared: `schemas/workshop_wire.fbs` and generated code, `PhysicsGpuAbi*`, `WorkshopPhysicsEngine.cs`, `BundleValidator.cs`, `SignalBundleValidation.cs`, `WorkshopPhysicsCompiler.cs`, `WorkshopGpuDevice.cs`, `RuntimeSources.props`, tracking docs. Different tables; merge at the token.
- **ENGINE-ONE-WAY-INSTALL:** planning only; no overlap.
- **Replan trigger:** islands-sleep publishes a wake not keyed on `Supplied`, or a `WakeRequests` surface other than its contract's.

## Tasks & Acceptance

**Execution groups:**
1. **G1 Declarations and supply graph.** D1–D2, D4–D6, D12; tick inputs, wire, ABI. Tests: ND1, ND2, U1, R1.
2. **G2 Store-paid drives.** `Assign`, `Supplied`; SD1–SD7, SD11, SD13–SD15, W1, W2, SD12, EL-199 B1–B4, EL-196 B5–B7, re-qualification; then delete the eleven built cases. No W2 producer (D10 as amended).
3. **G3** moved to ENGINE-SUPPLY-SHAFT-SOURCE (split taken).
4. **G4 Standing draws, closure, records.** SD8, SD10, SD12, EL-199 B1–B4, EL-196 B5–B7, re-qualification, the 90 cards (EL-233's `:23` rating line among them), deferred-work, index, TODO; then the symbol and prose check (Verification).

**Split taken.** Decided 20 Dec 2026 by the coordinator under owner delegation, after the third re-audit failed D9 (sequencing, not a cut). This slice is G1+G2+G4 and has no `SupplySourceShaftDescriptor`, no `ElectricalSourcePayment.Shaft`, no shaft wire payment value, no shaft ABI fields and no `Turning` flag (no placeholder). D9, SD9 and the audit findings F1 and F2 are [ENGINE-SUPPLY-SHAFT-SOURCE](../planning-artifacts/epics.md#story-engine-supply-shaft-source-a-supply-source-paid-by-shaft-work)'s design inputs.

**Acceptance** (story rows SD1–SD10 in story order, SD9 moved to ENGINE-SUPPLY-SHAFT-SOURCE; the holding row keeps [`supply-demand-holding-drive`](../planning-artifacts/epics.md#supply-demand-holding-drive); oracles in run log E3 and E5):
- **SD1** cadence: the source-store form is `DriveLedgerGrantTests`' cadence theories. Store-node form, own rig: a rotor (0.1 kg·m², 20 N·m cap, target 10 rad/s) on a 0.5 J store node at 60/120/240 Hz, each assertion with the defect it excludes:
  - at 1/60 s, the tick boundary every cadence shares, the spin agrees across the three cadences within 1 % (defect: a share released per tick, B/N, which differs by cadence);
  - at 1/60 s the spin is at least 3τh/I = 1.25 rad/s, the closed-form floor of three substeps at the 20 N·m effort cap that the store can pay (defect: B/N gives 0.50 rad/s at 60 Hz and 0.98 rad/s at 120 Hz);
  - at every tick the rotor's energy is at most the 0.5 J store (defect: energy created beyond the store);
  - by 0.1 s the store fails the payable test and the rotor's energy lies in [0.43, 0.50] J (defects: a store left unspent below the band, overpayment above it).
- **SD2** drive and charging share a 120 W source 100.01 : 100 (box 0.60 m/s, store 6.0 J), as the story states, the drive's `MaxPower` 10⁶ W (D11), except the servo's stopping acceleration: 480 m/s², not the story's 10 m/s². The servo command slews by a·h a substep ([Constraints §2](../../docs/design/constraints-drives-and-transmissions.md#declaration-data)), so at 10 m/s² it ramps over the whole 0.1 s and the box reaches about 0.90 m/s (G2 trace, run log E12); at 480 m/s² it reaches 1 m/s in the first substep, as the story's derivation assumes. Flagged to the coordinator.
- **SD3** drive and kick on one store (kick from 7.9998 J, 2.90 m/s; dust share admits no kick), as the story states.
- **SD4** [holding drive](../planning-artifacts/epics.md#supply-demand-holding-drive): 1 J kept exactly for 2 s; 0 J and 2⁻²⁰ J drop 1.23 m; capacities 0 and 2⁻¹³² refused, 2⁻²⁰ and 2⁻¹³¹ served; 10 s shared with a launcher, then `Fired`.
- **SD5** can accept nothing: a 120 W, 10 J source charging a full 1 J launcher store (charging 200 W) is debited exactly 0 over 1 s (defect: 1 J per tick, empty by 0.09 s); after the launcher fires the next tick's debit is positive.
- **SD6** two drives on one 1 J, 120 W source lose supply on the same tick and spin down with no further debit; an unlimited source keeps both at speed for 10 s, balance unchanged, debit positive; Reset restores the authored balance.
- **SD7** a source's grant counts only while its own store is payable: 2⁻²⁰ J drops 1.23 m ± 2 % in 0.5 s; 1 J holds within 0.5 mm for 2 s.
- **SD8** a 10 W standing draw on a 1 J, 120 W source leaves 0.5 J ± 2 % at 0.05 s and reads unpowered within one tick of the empty test; control, a no-target consumer leaves exactly 1 J for 1 s while reading powered.
- **SD10** 5 W and 20 W draws each alone on a 10 J source drain 1 J and 4 J in 0.2 s, both on one 5 J, each ± 2 % (defect: rates unread, both alike).
- **SD11** (carried) a drive on a 48 W lane and a store node, 10 kg box, F 100 N, 2 m/s: first-tick speed through `LawWorld.Step` is 0.0200 m/s (lane alone, empty store), 0.0833 m/s (store alone, both ample). With a 0.80 J store shared with a store-only drive, the wants (0.417 J and 0.317 J, sum 0.733 J) stay covered for the whole first tick, so both boxes gain the effort-capped 0.0833 m/s ± 1 % in both declaration orders (defects: a want ignoring the lane makes the sum 0.833 J, the store short and split by demand, the store-only box about 0.078 m/s; an order split starves one row).
- **SD12** an electrically fed jet's source debit equals the energy it took, never above its grant.
- **SD13** (carried) two store-node drives, 100 N and 50 N, target 1 m/s, 1 kg boxes, on a full 0.03 J store: when it is spent their speeds stand 2.0 : 1 ± 10 % (defect: an equal split, 1 : 1).
- **SD14** (carried) a launcher's full shot precedes a moving store-node drive: the drive, a revolute velocity drive on a gravity-free wheel (20 N·m, rated 10 rad/s) held at 0 rad/s until the request tick, is commanded to 10 rad/s in the same tick inputs as the release request, which is admitted at the head of that tick's first substep: the request reads `Fired` and its box leaves at the full-shot speed ± 1 % (defect: the drive spends the charge first, `Uncharged`); control, request withheld, the commanded drive turns its wheel above 1 rad/s.
- **SD15** (carried; SD1's full payment) a moving store-node drive (20 N, 1 m/s, 10 kg) on a 10 J store: at 0.5 s the store has fallen by the committed drive work, 5.0 J ± 0.1 J (defects: no debit, 0 J; debit of reserved shares, 10 J).
- **W1** two islands on one store node, no jet, kick or launcher on it: a moving drive spends the store at L4 while the holding load's island sleeps; when the store's own balance fails the payable test the load wakes and falls more than 0.2 m within 0.25 s. No reservation precedes L4 on that store, so W2's condition never holds and only the `Supplied` wake can fire.
- **W2** SD4's holding rig, island asleep, with a store-fed jet on the store enabled during Run, whose pre-L4 reservations take the balance: the load wakes and falls more than 0.2 m within 0.25 s of the store first reading unpayable; control, the jet off, the load stays asleep. A jet's reservation is the energy L8 debits in the same substep, so the wake is the row rule's payable count (D10 as amended).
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
5. 20 December 2026: third re-audit of `0ddab889` (F1, F2 on D9; F3 on SD1). Split taken: G3, D9 and SD9 moved to ENGINE-SUPPLY-SHAFT-SOURCE with F1 and F2 as its design inputs; D4 is {Store, Unlimited}; SD1 asserts cadence agreement, the store bound, the final band and a closed-form floor instead of the recursion value; the §1 shaft note restored to main (run log E7).
6. 20 December 2026: final check, one low finding: EL-233's `:23` rating line, orphaned by the split, stays a G4 Docs item here; the Verification check gains prose patterns, and the 26 prose cards they find join the card list, now 90 (run log E5, E8).
7. 20 December 2026: G1 implemented on `ddfa28bb` (declarations and supply graph; ND1, ND2, U1, R1 less its standing-draw case, a D1 composition test, and SD6 less its Reset clause); deviations and the W1/W2 replan read in run log E10.
8. 20 December 2026: G4 built before the publish token (coordinator): D5 (SD8, SD10, R1's standing-draw case, the package rule), the 90 cards and readiness docs, deferred-work and the index; SD12, EL-199 B1–B4, EL-196 B5–B7 and re-qualification move to G2 with the published wake code; deviations in run log E11.
9. 21 December 2026: G2 built after the merge of `c0dd3803` (`293bcbfc`): `Supplied` and the store payer; SD1–SD5, SD7, SD11–SD15, W1, W2, EL-199 B1–B4, EL-196 B5–B7 as Runs; SD6's Reset clause on the extended Battery Reset case; D10 amended (no W2 producer); SD2's stopping acceleration 480 m/s² for the servo slew; the eleven built cases deleted with their Run cover (run log E12).
10. 21 December 2026: two pre-existing allocators exposed by the full round, fixed by coordinator rulings under owner delegation. Every closed-set validity check uses the strongly held `ClosedSet.IsDefined` instead of `Enum.IsDefined`, whose weakly cached member table was rebuilt after each full collection (`2a7278ac`). The per-tick and per-check interaction reads sort plain arrays instead of generic-virtual LINQ, whose dispatch cache was rebuilt after each collection, each with the same total order (`d5884c76`). Status set to review (run log E12).
11. 21 December 2026: review repair of `1e2c4c25` (`e68001ff`): the checks follow the source's payment route (H1); standing-draw debits validated (B-L1); Admit padding (B-L2); D2's refusals typed in `SupplyTopology` and an unreachable draw source refused at admission (B-L3); D10's reservation wording corrected (I-L1). Status stays review (run log E13).
12. 21 December 2026: final repair (`53c47580`): admission requires a standing draw's bound source to be its route's one source (`StandingDrawSource`, replacing `UnreachableSource`); refusal comments corrected (N1). Status stays review (run log E14).
13. 21 December 2026: published `4798e370` by fast-forward from `c0dd3803` after SnapshotApproval; status done (run log E15).

## Review Triage Log

- Planning audit, 20 December 2026: 15 findings (F1 high; F2–F4, F9 by the D9 redesign; F5–F8 medium; F10–F15 low), all accepted and repaired in this revision; mapping in run log E5.
- Planning re-audit of `dff2ef67`, 20 December 2026: 7 findings (1 high, 4 medium, 2 low), all accepted and repaired; run log E6.
- Planning re-audit of `0ddab889`, 20 December 2026: 3 findings (F1, F2 on D9; F3 on SD1), all accepted; F3 repaired here, F1 and F2 carried with D9 to ENGINE-SUPPLY-SHAFT-SOURCE under the split; run log E7.
- Blind and informed implementation reviews of `1e2c4c25`, 21 December 2026: both Fail; H1, B-L1–B-L3, I-L1–I-L6 all accepted and repaired in `e68001ff`; run log E13.
- Re-reviews of `e68001ff`, 21 December 2026: E13 findings pass; N1 (Low) and the sole-source draw observation (ruled) repaired in `53c47580`; run log E14.

## Design Notes

**Element-free answers.**
- *Behaviour:* sources, stores and consumers pay rows and lanes by reachability; no element is named.
- *Reusable:* any package declares a store node, payment kind or standing draw as data.
- *Declared:* package supply graphs and parameters; enums at every boundary.
- *Execution:* L2T grants and routes; L4 unchanged; L8 commits debits as today.
- *Ownership:* the supply graph owns routes; the ledger owns payment; packages own data.
- *Generality:* one payment table, one reservation.
- *Deleted:* node ratings, `IElectricalElement`, the eleven built cases.
- *Uncertain:* a store node at the payable boundary may flicker; the payable test stays the one rule (Risks).

**Deletes:** `ElectricalNodeDescriptor`, `ElectricalRole`, `IElectricalElement`, `ElectricalPayload.Nodes`, the `BundleValidator` node checks, the `Role == Consumer` oscillator key, and the eleven built cases (`DriveLedgerResolutionTests` ×4 → SD13, SD14; `RowDebitTests` ×7 → SD15, SD11) once their Runs pass.

**Risks:**
- Changing `Resolve` touches every supply test helper.
- A store node at the payable boundary may flicker; the payable test stays the one rule.
- The 20-package and 90-card edits are wide; the bundle tests and the symbol and prose check prove them.

## Verification

- `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403 dotnet build CuriousContraptions.tests` (incremental), then scoped `dotnet test --no-build --no-restore --filter FullyQualifiedName~SupplyDemandTests` during work.
- One full local solution round at the end: zero failures, `Skipped: 0`; normal hooks.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`
- Symbol and prose check, empty except lines carrying "resolved by ENGINE-SUPPLY-DEMAND": `rg -n -P "ElectricalNodes|ElectricalRole|ElectricalNodeDescriptor|RatedVoltage|IElectricalElement|[Ee]lectrical nodes?\b.{0,80}\b[0-9.]+ ?V\b|rated voltage|node rated|node.{0,13}MaxPower|(Consumer|Switch|Source|LogicGate), (rated voltage )?[0-9.]+ ?V\b" -g '!docs/planning/elements/readiness/audits/**' -g '!_bmad-output/**' -g '!**/obj/**' .` The alternatives after the symbols catch card prose prescribing ratings: "Electrical node: rated 12 V", "rated voltage 12", "(Consumer, 12 V, …)" tuples and a node's MaxPower. At planning they add exactly the 26 prose cards and no code file.

### Acceptance-to-test table

| Row | Test |
| --- | --- |
| SD1 | `DriveLedgerGrantTests` cadence theories (source form); `SupplyDemandTests.AStoreNodeDriveSpendsItsStoreAlikeAtEveryCadence` |
| SD2 | `SupplyDemandTests.ADriveAndStoreChargingShareOneSourceByTheirRequests` |
| SD3 | `SupplyDemandTests.ADriveAndAKickOnOneStoreReserveTheDrivesShareFirst` |
| SD4 | `SupplyDemandTests.AHoldingDriveHasARowOnlyWhileItsStoreDelivers`; `AHoldingDriveNeverDrainsALauncherStoreItShares`; `EachHoldingDriveIsPaidByItsOwnStoreNodesStore` |
| SD5 | `SupplyDemandTests.AFullStoreRequestsNothingAndResumesWhenItsLauncherDrainsIt` |
| SD6 | `SupplyDemandTests.AnEmptySourceStopsBothDrivesTogetherAndAnUnlimitedOneNeverDrains`; Reset clause `MotorTests.ResetRestoresTheAuthoredRotorAndZeroesTheDriveStateAndLamp` |
| SD7 | `SupplyDemandTests.ASourcesGrantCountsOnlyWhileItsOwnStoreIsPayable` |
| SD8 | `SupplyDemandTests.AStandingDrawDrainsItsSourceAndAnUntargetedConsumerDrainsNothing` |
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
| D1 composition (G1) | `SupplyDemandTests.AStoreNodeJoinsItsDrivesPayerSetOnlyWhileItsStoreIsPayable` |
| EL-199 B1–B4 | `MotorTests.TheBatteryPaysExactlyTheMotorsCommittedDriveWork`, `AStalledMotorDrawsOnlyItsStallCharge`, `ADepletedBatteryStopsDrivingAndTheRotorSpinsDown`, extended `ResetRestoresTheAuthoredRotorAndZeroesTheDriveStateAndLamp` and `ASavedMotorLoadsWithItsSpeedTorquePoseAndWireAndSpinsAtItsSavedSpeed` |
| EL-196 B5–B7 | `MotorTests.BatteryDriveDemandTests` (nested, sharing the Motor fixtures; `MotorTests.Battery.cs`): `ASmallBatterySpentByItsMotorStopsItAndNeverRestartsIt`, `AnEmptyBatteryNeverOperatesAMotor`, `TwoMotorsShareOnePowerLimitAndNeverSpendMoreThanTheStore` |

# Run log: ENGINE-SUPPLY-DEMAND

Append-only. Contract: [spec-engine-supply-drive-demand.md](../spec-engine-supply-drive-demand.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Planning sources

20 December 2026. The planning agent was launched by the coordinator in worktree `lane-supply-demand` on branch `engine-supply-drive-demand` at `20a1f40f` (origin/main), clean tree at entry. Planning only: no source edits; one docs-only commit; not pushed.

**Read in full or by section:**
- `AGENTS.md`, `TODO.md`, `docs/testing-guidance.md` (defined interfaces, float rules, failure notes, stalled-work tolerance, acceptance cases);
- `_bmad/custom/bmad-loop-protocol.md` (capability probe, slice record, review tiers), the element-free design and review guides;
- `_bmad-output/planning-artifacts/epics.md`, Story ENGINE-SUPPLY-DEMAND (`:4714-4749`);
- `docs/planning/elements/readiness/engine-stories-index.md` rows 7 and the capability map;
- `deferred-work.md`: `#engine-supply-demand`, `#unread-electrical-node-ratings`, `#store-paid-drive-branch`, `#substep-grant-remainder` (resolved, not relied on);
- docs/design: Multi-Domain §1 (drive request, drive sources, drive ledger, empty source, unmet share, shaft-to-supply), §2, §4 (airflow shaft row); Architecture seam 2 (`WakeRequest` causes include a supply change);
- element cards EL-199 (B1–B4), EL-196 (B5–B7), CAT-051, CAT-042, EL-233, EL-060, EL-234, TH-04;
- the ENGINE-ISLANDS-SLEEP branch in `lane-tqc-b` (read only) and the ENGINE-SENSOR-VOLUMES contract in `lane-basketball-seam-flush` (read only).

**Probe citations (at `20a1f40f`):**
- `WorkshopPhysicsEngine.Supply.cs`: `PrepareTickSupply`, `GrantTickSupply`, `ReSplitUnmetShares`, `Leftover`, `Offer` (0 unless `ElectricalSourceRead.IsCharged`), `DriveSlotRequest`, `CollectStorageRequests`.
- `Rows/BudgetResolver.cs`: store branch (want, `BalanceShare`, `Delivers`, `Reserve`, holding cap), `ReserveShot`, `ResolveKicks`, `Unpaid`, `Deactivate`. `StorePayer` is set only at `ContactRowAssembly.cs:200` and `FiniteWorkAdmission.cs:114`.
- `Rows/LedgerProvision.cs` `Open` (payer index = store handle) and `Assign` (lanes only). `Rows/JointRowAssembly.cs:93-96` (prismatic row while `MotorActive`), `:127-130` (revolute row while `SupplyClosed`, rated power with P_max = +∞). `Rows/ServoCommands.cs:72-75` (`MotorActive` from `SupplyClosed`). `WorkshopPhysicsEngine.cs:503`, `:573` (`SupplyClosed = inputs.Supplied(...)`).
- `WorkshopPhysicsEngine.RowLedger.cs` `CommitRowLedger` (store and source payments, generic).
- `engine/gpu/SupplyRoute.cs` (`CompiledSupplyGraph.Resolve`, `Powered`, `TickControlComposition.Compose`); `WorkshopSupplyCompiler.StorageBindings`; `WorkshopGpuDevice.cs:186` compose call.
- `PhysicsGpuAbi.Electrical.cs`: source row 64 bytes, padding at 28 and 52–63.
- `Rows/CouplingRowAssembly.cs:159-172` `ShaftPaidRow`; `Rows/AirflowStep.cs:121-150` `ShaftAllowances`.
- `PrismaticDriveDeclaration.Validate` requires a finite positive `MaxPower` (hence D11).
- `schemas/workshop_wire.fbs`: `ElectricalSourceRecord`, `CapabilityElectricalSourceDeclarationRecord`, `CapabilitySupplyNodeDeclarationRecord`.
- `PhysicsTickInputs` crosses no wire: `BrowserGpuTransport.Stage` takes it in process.

**Packages declaring `ElectricalNodes` (20):** Battery, BothGate, Bumper, Cannon, Clutch, Counter, ElectricalNand, ElectricalNor, ElectricalOr, ElectricalXor, Fan, HoldTimer, ImpactSwitch, LinearPusher, Motor, PoweredGate, PressurePlate, SignalLamp, StateLatch, SystemClock. SignalLamp implements `IElectricalElement` only, with an `ActivationIn` signal port and no supply graph. No committed bundle JSON carries ratings. Node readers: `BundleValidator.cs:1003-1014`, `SignalBundleValidation.cs:206`, `BundleSchema.cs:24,109`, `BundleServices.cs:80`; tests in `tools/BundleElements.Tests` (BundleValidatorTests, SignalBundleValidatorTests, MechanicalProductAdmissionTests, BundleRoundTripTests:342, PackageReferenceTests:40) and `CuriousContraptions.tests` (RevoluteDriveTests, DirectionalCompositionTests, ComposableSupplyRoutingTests).

**`SupplySourceDescriptor` readers:** `SupplyBundleValidation.cs:68,126,198`, `RunControlBindings.cs:28,83`, `WorkshopPhysicsCompiler.cs:501,648`, `WorkshopSupplyCompiler.cs:77`, `CompiledIdentityMap.cs:264`, `DeclaredPhysics.cs:93`. Only `elements/Battery` declares a source.

**The eleven built cases (`#store-paid-drive-branch`):** `DriveLedgerResolutionTests.DrivesOnOneStoreSplitItsBalanceByDemand` (.006f,false), (10f,true) → SD3; `DriveLedgerResolutionTests.AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives` (true), (false) → SD4; `RowDebitTests.AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge` → SD4 (store balance) and SD3 (store at commit); `RowDebitTests.ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether`, six rows → SD11. Each is deleted once its Run passes; the deletion records its covering test.

**Advisor checkpoint:** approach reviewed before writing (store node vs power-limited source forms, node deletion, shaft row reuse, sleep wake, acceptance numbering); its points are reflected in D1–D11 and W1.

## E2 Decision derivations

**D1/D10, why the existing wake suffices.** A store node is powered at tick start from the committed store read. A store spent within a tick (a `FiniteWorkActuator` full shot, kicks) is left below its minimum payable work at commit, so the next tick's resolution un-powers the node, `Supplied(slot)` turns false, `SupplyClosed` changes and ENGINE-ISLANDS-SLEEP's supply-change wake fires. Within the spending tick the row itself goes `Unpaid` at L4 (the store no longer delivers), which is ENGINE-ROW-KERNEL behaviour. A store node at a payable balance never strands a sleeping drive: its row is unchanged while it delivers.

**D9, start-up.** Powered state cannot depend on the credit: no route, no requests, no resisting row, no absorbed work, no credit. So the source is powered while enabled and its coordinate turns above the rest speed (`ActuatorObservations.RestSpeed`), and its first turning tick offers 0. Drive lanes on it are then unpaid for that one tick (1/120 s at 120 Hz). Multi-Domain §1's "a closed source's lane holds a positive substep share" is amended for shaft sources by a note (landed with this plan). The credit is η·A_{n−1}, capped at P_rated·dt, and expires after one tick, so the shaft stopping stops supply within two ticks; nothing is stored.

**D9, one row law.** The airflow shaft row resists with min(τ_max, P_shaft/|ω|)·h, τ_max = P_shaft/ω_r, allowance E_shaft from substep k−1. Written as min(P_draw/(η·ω_r), P_draw/(η·|ω|))·h it is the generator law with η = 1 and P_draw = P_shaft. The allowance period is the payer's grant period: a substep for a jet's L2S balance, a tick for a source's L2T grant. EL-233's declared max torque maps to ω_r = P_rated/(η·τ_max) in its package parameters (60 W, 0.8, 10 N·m give 7.5 rad/s).

## E3 Oracles

**SD5.** Source 10 J, 120 W (1 J per tick at 120 Hz); launcher store 1 J full, charging power 200 W. Correct: headroom 0, request 0, debit 0 every tick. Defect (headroom ignored): request 1.667 J, grant the whole 1 J, source empty after 10 ticks (0.083 s). After the release fires the store is below full and the next tick's request is min(headroom, 1.667 J) > 0.

**SD8.** 10 W draw, 1 J source rated 120 W: 0.0833 J per tick; 6 ticks (0.05 s) leave 0.5 J; ± 2 % is 0.01 J, inside the 0.083 J gap to a one-tick error. Empty after 12 ticks; the route reads open on the first tick whose balance fails the payable test. Control: no-target consumer requests 0; balance exactly 1 J (zero request is the contract).

**SD9.** I = 1 kg·m², ω₀ = 20 rad/s, frictionless hinge; generator η = 0.8, P_rated = 60 W, ω_r = 7.5 rad/s (τ_max 10 N·m); store 100 J empty, charging 100 W, so D_n = 0.833 J per tick and P_draw = 60 W. Resisting torque 60/(0.8·ω) = 3.75 N·m at 20 rad/s; absorbed power 75 W while ω ≥ 7.5 rad/s. After 1 s the flywheel holds 125 J (ω ≈ 15.8 rad/s), loss 75 J. Store gain 60 W × (1 − 1/120) s ≈ 59.5 J; ratio 0.793. Defects: no η (absorb 60 W, deliver 60 W) 1.0; η applied twice 0.64. Band [0.75, 0.81] is within half of each gap. No load: no row, ω stays 20 rad/s (defect: a brake sized by P_rated loses 75 J, ω ≈ 15.8 rad/s, 79 %). Stop boundary: the hinge reaches a travel limit; the credit of the last turning tick is spent in the next tick and none after.

**SD11.** Run form of the built rows: a 1 kg box on a μ = 0 guide, zero gravity, prismatic drive F_max 100 N, v_max 2 m/s, `MaxPower` 10⁶ W (D11); source lane 48 W at 120 Hz gives a 0.4 J tick grant against a 1.667 J request, so G_sub = 0.1 J; store 20 J (ample), 0.3 J (short) or 0 J. Velocity change over the first substep = cap ÷ m: lane alone 0.0500 m/s; store alone and both ample 0.2083 m/s (effort cap); store short with a second store-only drive, 0.125 m/s for the mixed row in both declaration orders; empty store 0.0500 m/s. Defects as `RowDebitTests:70-89` states (order-dependent split, want ignoring the lane, lane not counted). ± 1 % sits inside half of each gap.

**SD10.** 5 W and 20 W on 10 J, 100 W sources: 0.2 s gives 1.0 J and 4.0 J, and 5.0 J together (requests below the limit, so no proportional cut). Defect: rates not read, the two fixtures draining alike.

**W1.** Free fall from rest: 0.5·9.81·t². A wake within two ticks (0.017 s) leaves 0.233 s of fall by 0.25 s, 0.27 m; threshold 0.2 m. Defect: the load stays within 0.5 mm.

## E4 Revisions after the closing advisor check

20 December 2026, after commit `6e91717e`. Correction to E1's advisor line: the first check's points were reflected except one wake case, closed here.

- **W2 producer (D10).** A `StoredAirflowInput` jet on the holding drive's store reserves by request before L4. If its request takes the balance but it spends little, the holding row is unpaid every substep while the store still passes the payable test at commit, so `Supplied` never changes and a sleeping load would float. Sleeping islands are not assembled at L4, so the wake cannot come from the row's paid-to-unpaid change. The producer is store-keyed: after the pre-L4 reservations, a store failing `Delivers` on its unreserved balance wakes every drive whose `DriveStores` entry names it. W2's rig: SD4's holding drive and 1 J store plus a jet whose per-substep request exceeds the balance, enabled during Run with the load's island asleep; the load falls more than 0.2 m by 0.25 s whether the jet spends its reservation (then W1's path also fires) or not.
- **D9 powered input.** The turning test needs the coordinate's speed on main. Instead of widening `Resolve`, L8 writes a `Turning` flag into the shaft source's committed state (padding at 56), read through `ElectricalSourceRead` and the payment table's charged column.
- **D6 interface.** `IElectricalElement` is the Electrical domain marker (`BundleSchema.cs:24`, `PackageReferenceTests.cs:40`, `BundleRoundTripTests.cs:341`); it is deleted and `ISupplyElement` derives from `IPuzzleElementDeclaration` and takes that role. A scan of `elements/*/*ElementDeclaration.cs` finds SignalLamp the only package implementing `IElectricalElement` without `ISupplyElement`.
- **SD9 band** widened to [0.72, 0.89]: half of the gaps from 0.80 to 0.64 (η twice) and to 1.0 (no η).
- **SD1 mapping.** The source-store form is `DriveLedgerGrantTests`' cadence theories, unchanged; the store-node form is one added inline row on `AStalledGrantBoundDrivePushesWithItsGrantTermAtEveryCadence`, not a parallel scenario.
- **Decision phrase** now on each of D1–D11; D4's Unlimited debit wording made single.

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

## E5 Planning audit repairs

20 December 2026, after `83375c21`. The coordinator's independent planning audit raised F1–F15, all accepted; the coordinator's rulings are recorded in the contract as decisions. Status reverted to draft, sprint-status to backlog, index row 7 to "Planning audit". Superseded plan text (E2's D9 derivations, E3's SD9 and SD11 oracles, E4's W2-only wake note for W1) is replaced by this entry.

**Finding map.**
- F1 (a) → SD13, (b) → SD14, (c) → SD15. Built cases now map: `DrivesOnOneStoreSplitItsBalanceByDemand` → SD13 (and SD3); `AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives` → SD14; `AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge` → SD15; `ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether` → SD11.
- F2, F3, F4, F9 → D9 redesign (below), `MaxTorque` and `CutInSpeed` on the descriptor, ω_r and `RatedShaftSpeed` deleted, `ActuatorObservations.RestSpeed` not used, the §1 note rewritten without the exception.
- F5 → SD1 store-node rig. F6 → SD11 per first tick. F7 → `PowerInputSupplied` (existing, used by `WorkshopSupplyCompiler.StorageBindings` for the same one-potential-supplier rule) and new `WorkshopEditRejection.StoreRouteTarget`; R1 covers storage, standing-draw and continuous-work targets. `SupplyTopologyRefusal` (`SupplyServices.cs:19`) needs no member: these are compile refusals after topology admission.
- F8 → card list below and the Verification symbol check. F10 → `ClutchTests.cs:1213` (graph-less `new([], new([], [], []))` payload) and `ComposableSignalNodesTests.cs:268` (payload `Nodes`). F11 → `ElectricalPayload.SupplyGraph` required; ND1 refusal. F12 → W1 rebuilt. F13 → overlap lists completed. F14 → split excludes every shaft symbol, wire value and ABI field. F15 → SD2 `MaxPower` 10⁶ W; Powered Gate tests named; D12.

**D9 feasibility (design used: previous substep).** A substep runs `Resolve` (caps, `RowCapture.cs:81`), the solve, `Charge` (`:90`), `RecordShaftAllowances` (`:93`), `CommitRowLedger` (`:103`). A drive's debit is its L8 charge, known only after the solve, so the brake row's impulse cannot be sized from the same substep's debit without a trial solve, which the kernel forbids. Sizing from the substep's grants is possible but wrong: a holding drive on a delivering route has a positive grant (§1, drive sources), so a holding Powered Gate would brake the shaft. So the brake in substep k absorbs D_{k−1}/η, D_{k−1} the work debited from the source in substep k − 1, a tick's grant-time debits (storage credits, standing draws) counted 1/N in each of its substeps. D is kept in the source state padding (52) so a discarded candidate rolls back with the world. Latency: one substep (2.08 ms). Delivery not backed by absorption is bounded by one tick's offer, because the offer is set at L2T from the committed speed: if the shaft stops mid-tick the rest of that tick's grant is still paid, and none after (`Turning` clears at commit). At 60 W and 120 Hz that is 0.5 J, inside EL-233 Q3's 1 J. A holding drive's charges are within its allowance and not debited, so it never brakes the shaft and its row is that of any delivering source: it holds within the 0.5 mm Joint Rest Error while the source offers (SD9 (e)); when the shaft falls below cut-in, the source is unpowered at the next tick boundary like an empty source, so the brake latency never touches the holding row.

**Offer formula reconciliation.** The ruling's offer min(τ_max·|ω|, P_rated)·η treats `power_limit` as shaft power, which caps delivery at 48 W. EL-233 (`EL-233-generator.md:50-52`) makes `power_limit` the delivered limit ("loads drawing P watts (P ≤ power_limit)") and states 6 rad/s at 10 N·m absorbs 60 W and delivers 48 W. The contract uses min(η·τ_max·|ω|, P_rated), which matches both statements at 6 rad/s and lets a fast shaft deliver the full 60 W. The coordinator should confirm or reverse this reading at re-audit; only SD9 (a)'s numbers change if reversed (delivery 48 W, gain ÷ loss still 0.8).

**SD9 oracles.** (a) I = 1 kg·m², ω₀ = 20 rad/s: offer min(0.8·10·20, 60) = 60 W; a 100 W charging request is supply-limited to 60 W; absorbed 75 W (3.75 N·m at 20 rad/s, under 10 N·m); after 1 s the flywheel holds 125 J (ω ≈ 15.8 rad/s, offer still 60 W since 0.8·10·15.8 > 60); gain ≈ 60 J, ratio 0.80 (one substep of lag moves it by under 0.3 %). Defects: no η 1.0, η twice 0.64; band [0.72, 0.89] is half of each gap. Upper bound gain ≤ 0.8 × loss + 0.5 J. (b) I = 100 kg·m², ω = 6 rad/s: offer min(48, 60) = 48 W ≥ 30 W, so 30 J delivered and 37.5 J absorbed (6.25 N·m); ω falls to about 5.94 rad/s. Defect: η applied twice, 24 J; ± 2 % = 0.6 J. (c) I = 1000 kg·m²: at 0.95 rad/s `Turning` is clear, offer 0; at 1.05 rad/s offer 8.4 W ≥ 5 W, 5 J delivered, ω stays above 1.04 rad/s for the second. (d) A travel stop arrests the shaft; charging ends within the tick it stops plus one substep. (e) No load: nothing debited, no row; the 20 rad/s flywheel keeps its speed. Holding drive (SD4's load) on the generator: held within 0.5 mm for 2 s, nothing debited, ω ≥ 19.8 rad/s. Defect: braking by grant absorbs 75 W, leaving 50 J at 2 s (ω ≈ 10 rad/s).

**SD1 store-node oracle.** Rotor 0.1 kg·m², τ cap 20 N·m, target 10 rad/s, store 0.5 J. The sole row's B_share is the whole balance; its want per substep, 20·h·10.0001 ≈ 0.417 J, is under 0.5 J at first, so the cap is τ·h: 200 rad/s², 2.0 rad/s at 0.01 s at every cadence (substeps are 480 Hz at every cadence). The store is spent near 3.16 rad/s (0.5 J of rotor energy) and the spin settles at √(2·0.5/0.1) = 3.16 rad/s by 0.1 s. Defect: a share released per tick as B/N (N = 8 at 60 Hz) caps the first substeps at 0.0625 J ÷ 10.0001 rad/s, about 3 N·m, 0.3 rad/s at 0.01 s.

**SD11 per first tick.** 10 kg boxes, μ = 0, zero gravity, F 100 N, target 2 m/s, `MaxPower` 10⁶ W. Lane: 48 W at 120 Hz, a 0.4 J grant against a 1.667 J request, G_sub = 0.1 J. Over the first tick (4 substeps): lane alone 4 × 0.1/2.0001 ÷ 10 = 0.0200 m/s; store alone or both ample, effort cap 4 × 0.2083 ÷ 10 = 0.0833 m/s; empty store 0.0200 m/s. Store short, 0.3 J, with a store-only drive: wants W = 0.4167 J and W − 0.1 J, so the store-only share is 0.3·W/(2W − 0.1) = 0.1705 J and its cap 0.0852 N·s; first-tick Δv 0.0341 m/s at the tick-start balance. Inter-substep drift: the debits over the tick (store-only about 0.0073 J, the mixed row's store part about 0.0074 J) are under 5 % of 0.3 J, so the realised Δv lies in [0.0322, 0.0345]. Equal split gives 0.0300 m/s; the −5.6 % edge (0.0019) is under half that 0.0041 gap. Order split gives 0 or 0.060 m/s.

**SD13.** Wants 0.2084 J and 0.1042 J per substep against a 0.03 J store: shares split 2 : 1 every substep and both rows are share-limited, so impulses stand 2 : 1 and speeds 2 : 1 until the store fails the payable test (boxes 1 kg). Equal split gives 1 : 1; ± 10 % sits inside half the gap.

**SD14.** Store full at 1 J, shared by the launcher (`FiniteWorkActuator`, target 6 m/s, 0.5 kg box) and a store-node drive (F 100 N, 1 m/s, 10 kg box) whose route passes an And gate whose condition source is enabled on the request tick (`LawScene.Gate`; a per-tick enable added to the harness if missing). In the release substep the full shot is reserved at the L2S head and the drive gets what is left. Defect: the drive reserving first leaves the store below full, so the request reads `Uncharged`. Control: request withheld, the drive accelerates its box from the same store.

**SD15.** F 20 N on 10 kg: 2 m/s², 1 m/s at 0.5 s, box energy 5 J; the store falls by the committed drive work, 5.0 J. Defects: no debit (falls 0 J); debit of reserved shares (20·h·1.0001 J per substep for 240 substeps, 10 J). ± 0.1 J.

**W1 rig.** One store node (1 J) feeds a holding drive (SD4's load, own island) and a moving drive (F 100 N, 1 m/s, 10 kg box, other island) gated by a condition source enabled after the load's island is reported asleep. No launcher, kick or jet reserves on the store, so the W2 producer cannot fire. The moving drive spends the store at L4; when the committed balance fails the payable test the next tick's `Supplied` turns false and the islands-sleep wake fires; the load falls more than 0.2 m within 0.25 s (free fall 0.27 m after a two-tick wake).

**F8 card set (64 by symbol, 26 by prose: 90).**
- Delivered packages, one-line resolved note at delivery (19): CAT-005, CAT-013, CAT-016, CAT-017, CAT-020, CAT-024, CAT-025, CAT-026, CAT-027, CAT-033, CAT-037, CAT-039, CAT-052, EL-196, EL-133, EL-134, EL-135, EL-136, EL-137 (the implementer confirms the EL-133–137 gate identities against `named-elements.md`).
- Current readiness docs, updated (3): `readiness/batch-b.md`, `batch-c.md`, `batch-o.md`.
- Historical audits, unchanged and excluded from the check (4): `readiness/audits/elements-batch-b.md`, `elements-batch-c.md`, `elements-batch-d.md`, `reaudit-group-3.md`.
- Undelivered parts, rewritten to the supply-graph form (38): CAT-012, CAT-021, CAT-029, CAT-032, CAT-036, CAT-038, CAT-040, CAT-056, CAT-059, CAT-068, CAT-072; EL-059, EL-060, EL-075, EL-079, EL-081, EL-082, EL-097, EL-100, EL-103, EL-109, EL-129, EL-130, EL-154, EL-163, EL-176, EL-181, EL-183; RAD-02, RAD-06, RAD-08, RAD-14, RAD-20; TH-04, TH-12, TH-21, TH-22, TH-30.
- Prose node ratings (26; added at the final check, E8), found by the Verification check's prose patterns and no symbol:
  - delivered packages, resolved note at delivery (9): CAT-015, CAT-018, CAT-028, CAT-035, CAT-042, CAT-051, CAT-063, EL-195, EL-199;
  - undelivered parts, rewritten to the supply-graph form with no rating (16): EL-233 (`:23`, "Electrical node: rated 12 V, as every part"; it stays here after the shaft split because D6 deletes node ratings in this slice), CAT-007, CAT-060, CAT-061, EL-037, EL-055, EL-061, EL-062, EL-068, EL-078, EL-095, EL-108, EL-164, EL-200, GAP-04, TH-36;
  - current readiness doc, updated (1): `readiness/batch-j.md`.
- These edits are G4 deliverables: a "resolved" note before delivery would be false. The prescriptive rewrites could land earlier, but they belong with D6 so that cards and code change together.

**D12 choice.** Refusal at bundle validation is simpler than routing: `QuerySource` keeps its Store-only charge reads, and an Unlimited or Shaft source has no balance to report.

## E6 Planning re-audit repairs

20 December 2026, after `dff2ef67`. The re-audit raised seven findings, all accepted. This entry supersedes E5's SD11, SD1, SD9 (b) and D9-bound text.

**1. SD11 (high).** `BudgetResolver.cs:84-86` gives each row its want when the store's want sum fits the balance, else min(want, balance × demand ÷ demand sum); equal demands split a short store equally, so E5's want-weighted prediction was wrong. Re-derived with 0.80 J: wants 0.41669 J (store-only, F·h·2.0001) and 0.31669 J (mixed, less its 0.1 J lane G_sub), sum 0.73338 J. Debits over the first three substeps (charge λ·v_after, 10 kg boxes): about 0.0076, 0.0153 and 0.0229 J, so the balance before substep 4 is about 0.754 J, still above the want sum: both rows are served their wants, both are effort-capped (0.20833 N·s), and each box gains 4 × 0.20833 ÷ 10 = 0.0833 m/s, independent of drift. Defect (want ignoring the lane): sum 0.8334 J > 0.80 J, so the store is short from substep 1 and each row gets min(want, balance ÷ 2): caps about 0.2000, 0.1981, 0.1942, 0.1885 N·s, store-only Δv about 0.0781 m/s. Gap 0.0052 m/s; ± 1 % (0.0008) is under half of it. An order split gives one row nothing from the store.

**2. D9 bound (medium).** E5's "one tick's offer" bound ignored a brake capped while the shaft decelerates: within a tick the capacity τ_max·|ω|·h falls below the owed work set by the tick-start offer, and dropping the difference loses absorption every substep. Repair: the owed brake work O (offset 52) accumulates debit ÷ η and is reduced by what the row absorbs, so the remainder is carried; it is dropped only below cut-in. To keep O bounded, the next tick's offer is reduced by η·O (otherwise a brake that stays capped would owe more every tick and the carry would never be absorbed). Bound: unbacked delivery = η·O, at most one substep's offer (the one-substep lag) plus one tick's capped shortfall. A discrete check (the substep recursion with a fixed tick-start offer and τ_max·|ω|·h capacity, I = 0.5 kg·m², ω₀ = 7.5 rad/s, 100 W request, run until ω < 1 rad/s) gives unbacked delivery 0.014 J for the carried design and 0.29 J when the capped remainder is dropped. SD9 (f) asserts ≤ 0.06 J, under half that gap. The §1 note at `multi-domain-simulation.md:26` states the same law and bound.

**3. SD1 (medium).** 0.01 s is not a tick boundary at 60 Hz; 1/60 s is shared by every cadence. Recursion with the ledger's charge λ·v_after (rotor 0.1 kg·m², 20 N·m, target 10 rad/s, store 0.5 J, want 0.41669 J per substep): substeps 1–3 are effort-capped (balance 0.500, 0.483, 0.448 J, each above the want); from substep 4 the balance is below the want and the cap is balance ÷ 10.0001. Spin at 1/60 s (substep 8) about 2.60 rad/s; the auditor's 2.73 rad/s assumes a different charge convention, so the test computes its expected value from the same recursion and asserts cross-cadence agreement within 1 %, which is the cadence property. At 0.1 s the store is spent; because the charge λ·v_after exceeds the kinetic-energy gain by λ²/(2I) per substep (about 0.05 J in total), the rotor ends near 3.0 rad/s (0.45 J), not the charge-free 3.16 rad/s: the band [0.43, 0.50] J replaces "3.16 ± 2 %", which correct code would fail. Defect (B/N per tick): 0.50 rad/s at 60 Hz, 0.98 rad/s at 120 Hz, 1.80 rad/s at 240 Hz at 1/60 s.

**4. SD9 (b) (medium).** Delivery is min(offer, demand) and does not depend on the brake, so the case now asserts the flywheel loss: 30 W ÷ 0.8 over 1 s = 37.5 J ± 0.75 J. Defects named for the brake: no η, 30 J; η applied twice, 46.9 J.

**5. W1 isolation (low/medium).** W2 now fires only when the store's balance passes the payable test and its unreserved balance after pre-L4 reservations fails it. In W1 nothing reserves before L4, so W2's condition is never met; when the moving drive spends the balance below the payable test, only the `Supplied` wake fires. One rule per cause.

**6. Wire value (low).** `WorkshopEditRejection` is not on the wire; `StoreRouteTarget` is a C# member only.

**7. ND1 (low).** Code input: the required, guarded `SupplyGraph` makes the value unconstructible. Serialized input: the bundle decode boundary refuses a payload missing the graph with a typed refusal; the test feeds the serialized form. No validator claim for an unconstructible value.

**SD14 harness pin.** The launch request is admitted in the first substep of the tick in which the gate closes, so the full shot is reserved before the drive's first paid substep.

## E7 Third re-audit: split

**Third re-audit of `0ddab889` (20 December 2026).** SD11, SD9 (b), SD9 (f), W1, W2, ND1 and SD14 passed, and SD1's recursion value (2.60 rad/s) was confirmed. Three findings:
- **F1 (D9 offer).** Subtracting η·O including the in-flight debit made saturated delivery depend on cadence: 0.89, 0.80 and 0.67 of P_rated at 60, 120 and 240 Hz.
- **F2 (D9 offer sign).** An offer at or below 0 while `Turning` broke §1's positive-share invariant.
- **F3 (SD1).** Matching the ledger recursion's value re-implemented the recursion in the test.

**Ruling.** Decided 20 Dec 2026 by the coordinator under owner delegation: take the pre-authorised split (sequencing, not a cut). This slice is G1+G2+G4.

**Split applied.**
- Contract: D9 and SD9 removed; their IDs stay as a pointer and a gap, with no renumbering. G3 and its files are removed. D4 is {Store, Unlimited}; D12 and R1 name Unlimited only. There is no `SupplySourceShaftDescriptor`, `ElectricalSourcePayment.Shaft`, shaft wire value, shaft ABI field (owed work at 52, `Turning` at 56) or `Turning` read, and no placeholder; the payment kind at offset 28 stays. Deletes lose `RowFamily.ShaftPaidAirflowRow`, now the follow-up's. The overlap with ENGINE-ISLANDS-SLEEP drops `.RowAirflow.cs` and `Rows/RowAssembler.cs` (G3 only); `.RowCapture.cs` stays as the W2 report's hand-off, now named in Files.
- Dependency check: no remaining row uses the shaft source. SD1–SD8, SD10–SD15, W1, W2, R1, ND1, ND2, U1, B1–B7 and the re-qualification rows name only store nodes, Store and Unlimited sources and standing draws. Airflow shaft text (`E_shaft`, `RecordShaftAllowances`, §4) is published airflow behaviour and stays.
- `docs/design/multi-domain-simulation.md:26` is restored to its `20a1f40f` text (identical line); the §2 note at :40 loses its shaft wording; the store-node parenthetical at :24 is unchanged. The diff against `20a1f40f` has two hunks, :24 and :40.
- Follow-up: ENGINE-SUPPLY-SHAFT-SOURCE (`engine-supply-shaft-source`, order 7a) is in epics.md after ENGINE-SUPPLY-DEMAND, in the index (row 7a; capability row of 1, EL-233:64), in sprint-status (backlog) and in the roadmap's row 3 (just before EL-233). It carries D9's law, F1 and F2 with their fixes, the cadence case at 60, 120 and 240 Hz, SD9 (a)–(f) with the (a) and (f) margins to be re-derived, its files, its Deletes and its own independent planning audit. ENGINE-SUPPLY-DEMAND's shaft contract and acceptance bullets point to it; its Unblocks count is 39 and its capability count 33.
- EL-233 pointers retargeted: card lines 12, 15, 64 and 104; `new-identities.md:33`; `delivery-batches.md:67`. Historical proposal rows (`new-identities.md:89`, `:118`, `:133`) and the audits are unchanged.

**F3 repair (SD1).** Four assertions, each with the defect it excludes:
- agreement across cadences within 1 % at 1/60 s: a per-tick share B/N differs by cadence;
- ω(1/60 s) ≥ 3τh/I = 3 × 20 × (1/480) / 0.1 = 1.25 rad/s, the closed-form floor of three substeps at the effort cap: B/N gives 0.50 rad/s at 60 Hz and 0.98 rad/s at 120 Hz;
- rotor energy at most 0.5 J at every tick: energy created beyond the store;
- [0.43, 0.50] J at 0.1 s: a store left unspent, or overpayment.

The recursion value and the spin parentheticals are dropped, so no assertion reproduces the recursion.

**Readiness marks** stay reverted: contract `draft`, sprint-status `backlog`, index row 7 "Planning audit", epics "Backlog; planning audit".

## E8 Final check: prose node ratings

**Finding (low).** The split orphaned the rewrite of `EL-233-generator.md:23` ("Electrical node: rated 12 V, as every part"). D6 deletes node ratings in this slice, so the rewrite stays a G4 Docs item here, named in the contract's Docs bullet. The Verification symbol regex missed the prose form.

**Repair.** The check gains prose alternatives: `[Ee]lectrical nodes?\b.{0,80}\b[0-9.]+ ?V\b`, `rated voltage`, `node rated`, `node.{0,13}MaxPower` and `(Consumer|Switch|Source|LogicGate), (rated voltage )?[0-9.]+ ?V\b`. Run against this tree with the same exclusions, the extended check hits 26 files the symbol-only check misses, all of them cards or readiness docs, and no extra code file. Every hit was read and states a node rating. The 26 join the card list (E5, prose group); the card count is 90. Research tables that say "Electrical node + source" with no rating are not matched and need no edit.

## E9 Ready for dev

20 December 2026. The coordinator's independent planning audit passed on `134ec1d2`. Readiness marks set in one docs-only commit: contract `ready-for-dev`, sprint-status `ready-for-dev`, index row 7 "Ready for dev", epics status line. Implementation is dispatched to a fresh implementer in worktree `lane-supply-demand` (branch `engine-supply-drive-demand`, base main `20a1f40f` plus the planning commits). The coordinator orders G1 (declarations and supply graph) first and a stop after it; G2 and G4 follow after the single merge of main, which brings ENGINE-ISLANDS-SLEEP, ENGINE-SENSOR-VOLUMES and ENGINE-ONE-WAY-INSTALL. G2's wake rows W1 and W2 are re-planned at that merge against the published islands-sleep wake design (its review repair adds a row-set-change wake that may subsume W1's `Supplied`-keyed wake and changes `WakeRequests`), which is this contract's own replan trigger.

## E10 G1 implemented

20 December 2026. G1 (declarations and supply graph: D1, D2, D4, D6, D11, D12; ND1, ND2, U1, R1, a D1 composition test, SD6 less its Reset clause) is one commit on `ddfa28bb`. The step-04 review layers have not run on this partial candidate; they run on the full candidate after G2 and G4.

**Full local round** (toolchain SDK 10.0.403, Node 26.12.1; 0 warnings, 0 errors in the playtest, solution and web builds): CuriousContraptions.tests 8631 passed; BundleElements.Tests 338; E2eRunner.Tests 374; Coverage.Tests 135; WorkerAotGuard.Tests 17. Failed 0, Skipped 0 in every project. The maintainability gate passes with 0 violations.

**Legacy deleted:** `ElectricalNodeDescriptor`, `ElectricalRole`, `IElectricalElement`, `ElectricalPayload.Nodes`, the `BundleValidator` node checks, the oscillator's `Role == Consumer` key, the SignalLamp Electrical reference, and all 20 packages' `ElectricalNodes`. No code file names them. The eleven built cases are deleted in G2, when their Runs replace them.

**Deviations from the contract:**
- D5 standing draw, and R1's standing-draw case, move to G4. (Corrected in E11: the Motor is not their consumer. No delivered package declares a standing draw.)
- SD6 is written without its Reset clause, which lands with G2's device harness.
- The payment route table is `ElectricalSourcePayments` in Abstractions `ElectricalSourceValues.cs`, beside the declaration it validates; the Files list is amended.
- `WorkshopPhysicsEngine.EnergyAccounting.cs` and `.RowLedger.cs` change in G1, so that a source debit goes through its payment route.
- `DriveStores` is composed, carried and validated in G1 but read by no row; `Assign` reads it in G2.
- D11: drive `MaxPower` is untouched.
- `TickControlComposition.Compose` and `CompiledSupplyGraph.Resolve` take a required `PhysicsEnergyStoreRead`.
- `ISupplyTopology.UpstreamStores` is new, beside `UpstreamSources`.
- D2's refusals run in `WorkshopSupplyCompiler.StorageBindings`, the route check the editor and the compiler share, not in a separate drive-store pass.
- `LawScene.Contact` takes several suppliers, one PowerIn edge each.
- The TS wire mock needed no change.
- The G1 baseline is `ddfa28bb`, not published main.

**Test-contract repairs (existing tests):**
- `SupplyControlPortRouteTests`: the new kind takes value 4, so the undefined kind becomes 5. Stores supply edges. Each kind refuses a foreign store field. The every-kind scene adds two Store probes: the Bumper with only a Store node on its spring store, test-scoped, because no delivered package declares a Store node until EL-234 and EL-095.
- `WorkshopPhysicsLawTests` reviewed list: the four D4 payment identifiers.
- `ComposableSignalNodesTests.ContactUsesOnlyItsDeclaredNode`: the composite keeps the clock's consumer on PowerIn (ND2) and gives the latch's contact its own power input.

**W1 and W2 replan read** (islands-sleep `92492df9` row rule: `SleepRowWatch.Compare` runs after `_ledgerProvision.Assign`; budget resolution is excluded):
- **W1 is subsumed** if G2 keys row presence on `Supplied(slot)` (a source lane or a payable store payer). A store that fails the payable test at tick start sets `DriveStores` to −1, so the drive's row goes, or its `StorePayer >= 0` flips. The watch compares that after `Assign` and wakes the island. No supply-change producer is added, and the deleted islands-sleep revolute supply producer stays deleted. The W1 test stays; the first sentence of D10 is rewritten. Rows of sleeping islands are still assembled, because `RowAssembler` has no sleep filter.
- **W2 is not subsumed.** The store still passes the payable test, so the row is unchanged. The shortfall arises in `BudgetResolver.Resolve`, after the watch. G2 needs one typed producer: Resolve reports the stores whose unreserved balance fails the payable test after the pre-L4 reservations, and RowCapture marks the bodies of rows paid by those stores between `_rowBudgets.Resolve` and `_wakes.Mark`, in the same substep. This adds a `WakeCause` member, amending islands-sleep D8's "ShapeChange is the one typed producer". The contract's W2 producer wording moves from the old `WakeRequests` API to that point.
- **Merge overlap:** `WorkshopPhysicsEngine.RowLedger.cs`, `WorkshopWireFlatBuffers.cs` and `workshop_wire.fbs`. The 208-byte body record leaves the source record's payment offset 28 unchanged.

## E11 G4 implemented

20 December 2026. G4 is built before the publish token, as the coordinator ordered: D5 with SD8, SD10, R1's standing-draw case and the package rule; the 90 cards and the readiness docs; deferred-work and the index; and the symbol and prose check. It is one commit on G1 `247dcc0a`. The step-04 review layers run on the full candidate after G2.

**Full local round** (SDK 10.0.403, Node 26.12.1; 0 warnings and 0 errors in the playtest, solution and web builds), all with Failed 0 and Skipped 0:
- CuriousContraptions.tests: 8634 passed.
- BundleElements.Tests: 338.
- E2eRunner.Tests: 374.
- Coverage.Tests: 135.
- WorkerAotGuard.Tests: 17.

The symbol and prose check (Verification) prints nothing outside its exclusions.

**E10 correction.** The Motor is not D5's consumer. EL-199:135 lists a standing demand on the Motor as a disqualifier, and :142 decides no stall draw. No delivered package declares a standing draw, so D5 is proven on law rigs and through the package rule. The first element to declare one uses `SupplyStandingDrawTarget` unchanged.

**D5 as built:**
- **Declaration.**
  - `SupplyStandingDrawTarget(Power)` names one Real watt parameter with a finite positive domain. A consumer declares at most one (`SupplyBundleValidation`: `Consumer.Target`, `Consumer.StandingDraw`).
  - The compiler sets the consumer node's `StandingDraw` (W) from the instance parameter.
- **Binding.**
  - `WorkshopSupplyCompiler.StandingDrawBindings` binds each draw to its one potential source.
  - A draw that two sources can reach is refused (`PowerInputSupplied`). A draw that no source reaches binds nothing.
  - A store node that reaches a draw is a `StoreRouteTarget`.
  - The editor and the compiler both call it.
- **Engine.**
  - A powered draw's request, P × the tick's duration, is one lane of its source's single `ElectricalSupply.Reserve`. Its grant is debited whole at grant, through the source's payment route, with no ledger lane.
  - A draw whose route is open (the source failed its empty test, or a contact is open) requests nothing.
- **Wire.**
  - New table `CapabilityStandingDrawBindingRecord`.
  - The supply node record gains `standing_draw`.
  - `CompiledSceneRecord` gains the required vector `electrical_standing_draws`.

**Deviations from the contract:**
- Standing draws follow the storage-binding pattern: a node field plus a binding table (`StandingDrawBinding`, `IElectricalSupplyPlan.StandingDraws`, `ElectricalSupplyPlan`'s third parameter, `CompiledSupplyGraph`'s trailing parameter, `SupplyResolution`/`PhysicsTickInputs.StandingDrawRoutes`). There is no `SupplyConsumerKind.StandingDraw`, because a draw powers no joint or transmission slot.
- **ABI.**
  - Standing-draw rows (16 bytes: source slot, f32 power, f32 debit, zero padding) follow the binding rows.
  - The header count is at 220. The header grows from 224 to 240 bytes, keeping a reserved zero tail at 224 that `WorkshopWireTests` asserts.
  - The candidate check keeps each row's declaration bytes, and the transaction bound gains one per draw. The same bound also changes in `WorkshopSimulation.ValidateEnergyTransactionCounts`.
  - `PhysicsGpuAbi.ReadStandingDraws` / `StandingDrawRead` read the rows. `ReadElectrical` validates them.
- **Test helpers.** `LawScene.StandingDraw` and `SupplyRoutes.Powered`.
- **Moved to G2:** SD12, EL-199 B1–B4, EL-196 B5–B7 and the re-qualification rows. They are not in the coordinator's G4 list, and they run with G2's store-paid drive and device harness. The status rows of EL-196, EL-199, CAT-042 and CAT-051 are therefore unchanged.
- **TODO is not edited.** It is shared by the lanes, and the coordinator records the slice at publication.

**Cards (E5, E8 classification):**
- **28 delivered cards.** Each hit line is true now and carries "resolved by ENGINE-SUPPLY-DEMAND".
- **54 undelivered cards.** Rewritten to the supply-graph form, with no rating and no resolved note.
- **Readiness.** batch-b, c, j and o are marked resolved.
- **Stale lines outside the check's hits, corrected as well:** batch-i:13 and batch-l:141, and the "node role" lines of EL-044, EL-049 and EL-179.
- **Not changed:** flat-state lines that count "one electrical node". They count supply-graph nodes and name no rating.

**Merge overlap for the one merge of main:**
- `PhysicsGpuAbi.cs` (`HeaderBytes`), `PhysicsGpuAbi.Header.cs` (offset 220 and the padding offset), and the trailing parameter of the `PhysicsWorldLayout` record. ENGINE-ISLANDS-SLEEP and ENGINE-SENSOR-VOLUMES may also add header counts.
- `PhysicsDeclarations.cs`, `CoreServices.cs`/`RuntimeServices.cs` (`CreatePhysicsScene`), `workshop_wire.fbs` and `WorkshopWireFlatBuffers.Compiled.cs`.
- **Known collision** (coordinator, 20 December 2026). ENGINE-SENSOR-VOLUMES also grows the header from 224 to 240 bytes and puts its passage count at word 220, and it publishes first. At the merge:
  - Sensor-volumes keeps word 220. The standing-draw count moves to the next free header word.
  - The header grows by another 16 bytes if that is needed to keep the reserved zero tail.
  - ENGINE-ISLANDS-SLEEP's 208-byte body record also shifts table offsets.
  - Every offset is re-derived from the layout code, never hand-patched.

**Maintainability gate (after b85055c9).**
- On `b85055c9` the gate failed with one violation, `FAIL CC 26 engine/gpu/ElectricalSourceDeclaration.cs:17 .ctor`: the standing-draw checks raised the `ElectricalSupplyPlan` constructor's complexity to 26.
- The follow-up commit moves the checks into three validators (sources, storage bindings, standing draws) with the same rules and messages.
- Results after the change: gate PASS with 0 violations; incremental build 0 warnings and 0 errors; the affected suites (ElectricalSupply, SupplyDemand, WorkshopWire, Battery, Motor) 265 passed, 0 failed, 0 skipped.

## E12 G2 implemented, closed-set check, ready for review

21 December 2026.

**Merge.** The one merge of main at the publish token is `293bcbfc`, which merges `c0dd3803` (ENGINE-SENSOR-VOLUMES, ENGINE-ONE-WAY-INSTALL and ENGINE-ISLANDS-SLEEP). It keeps both intents:
- Header layout. The passage count stays at header word 220, and the standing-draw count moves to word 224. The reserved zero tail now runs from 228, inside the 240-byte header.
- Scene parameters. Both trailing parameters (passage sensors, then standing draws) run through `CreatePhysicsScene`, `PhysicsSceneDeclaration`, the layout record, the compiler and the wire decode.
- Two semantic conflicts were repaired: the explicit Store payment on `PositionDriveArrivalTests`' sources, and the sleep phase on a hand-built body read.

**G2 as built** (`20806e67`, `2921a12d`, `7732e797`, `473d74a9`):
- A drive whose closed route reaches a powered store node is supplied: `PhysicsTickInputs.Supplied` reads `DriveStores`. Its row names that store as its payer (`LedgerProvision.Store`/`Assign`).
- SD1–SD5, SD7, SD11–SD15, W1 and W2 are Runs on law rigs. EL-199 B1–B4 and EL-196 B5–B7 run through the delivered Motor, Battery and Weight packages.
- SD6's Reset clause is on the extended Battery Reset case.
- The two-store holding case proves that a drive's store payer is its own route's store, in both declaration orders.
- `LawWorld.Step` takes held controls.

**W1 and W2: ruling W2.** The coordinator ruled "No W2 producer: accepted" (21 December 2026, under owner delegation), and D10 stays as amended. The analysis behind it (wording amended in E13):
- Airflow and capture reservations are debited in full at L8 in the same substep: airflow through `ReserveOtherReceivers`/`DebitAirflowReceivers`, and `ApplyCaptureReaction`, whose `_airflowReceiverWork` is debited at L8.
- A full shot (`ReserveShot`) reserves the whole balance only for the substep it is admitted, and only its work is charged.
- Every reservation is cleared at the next substep's `Open` (`LedgerProvision.Open`).

So a reservation-caused shortfall lasts at most one substep, about ½·g·h² ≈ 21 µm of fall. `SleepRowWatch`'s payable count wakes the island for both W1 and W2, so no supply-change or reservation producer is added. E10's "W2 is not subsumed" read is superseded.

**SD2 at 480 m/s².** The coordinator accepted this on two conditions: the 10 m/s² oracle must be genuinely unreachable under the Constraints §2 servo slew, and the test must still name a defect it catches. The derivation:
- At a = 10 m/s², the command slews about 0.0208 m/s per substep. The share cap G_sub/|v_t| (0.125 J per substep) binds only once v_t > G_sub/(F·h) = 0.125/0.2083 = 0.6 m/s.
- Until then, for about the first 0.06 s, the 100 N force cap binds and the box tracks the slew. Its speed at 0.1 s is set by the slew, not by the share. The trace gave 0.90 m/s: about 0.6 m/s at 0.06 s, then about 0.04 s at 60 N. The 0.60 m/s oracle cannot be reached at 10 m/s².
- At 480 m/s², the cap binds from the first substep: 48 × 0.125 N·s / 10 kg = 0.60 m/s.
- The 0.594–0.606 m/s band rejects both named defects. Serving the drive first gives 1.0 m/s and a store of 2.0 J. Serving charging first gives 0.20 m/s and a store of 10 J.

**B5 oracle history.** The test took three oracle attempts:
1. Height below the supplied peak failed, because the coast lifts the load to 0.40 m.
2. Mechanical energy plus 0.01 J, then plus 0.1 J, failed: the sum rose 0.11 J after the supply loss. No supply was present, and the sum omits the rope's elastic energy and the weight's rotational energy, so this is not a defect. The cause was not verified further.
3. The oracle was replaced:
   - Mark_0 is gold at Run start, as a precondition.
   - After the loss, `Supplied` stays false and `Work` stays at its value at the loss.
   - The coast peak over the first second bounds the rise over the last second.
   - The store is unpayable, and Mark_0 is slate at the end.
   - A 3,600 J control runs beside it.

No gameplay defect was established, and the bound was replaced, not widened.

**Deviation: nested class.** EL-196 B5–B7 are in the nested class `MotorTests.BatteryDriveDemandTests` (`MotorTests.Battery.cs`), sharing the Motor fixtures. EL-199 B1–B4 are in `MotorTests`.

**Built cases deleted, with their Run cover.** The `DriveLedgerResolutionTests` ×4 are covered by SD13 and SD14. The `RowDebitTests` ×7 are covered by SD15 and SD11. Every built store-branch case is now a Run.

**The full-round failure, and its root cause.**
- Two full rounds on `473d74a9` each failed one test: 8,807 passed, 1 failed, 0 skipped. The test was `SensorVolumeTests.AQuietApertureTickAddsNoAllocation`, where the aperture tick allocated 1,248 B more than its baseline (504 against 1,752).
- The test passed alone and beside SupplyDemand, Motor and IslandSleep.
- An exclusion bisect left the failure with the battery class in the run.
- It still failed with `DOTNET_TieredCompilation=0` (744 against 1,992).
- A heap walk between marker objects inside the no-GC window named the extra objects: 5 × `RuntimeType+RuntimeTypeCache` (840 B), 5 × `Enum+EnumInfo<UInt32>` (200 B) and 5 × `UInt32[]` (208 B).
- Cause: `Enum.IsDefined<T>` keeps each enum's member table in that type's runtime cache, which the runtime holds only weakly. A full collection frees it, and the next check rebuilds it on the calling thread. In a large process, `GC.TryStartNoGCRegion` starts with a full blocking collection, so the first measured window paid the rebuild. Per-tick callers include:
  - `WorkshopPhysicsEngine.cs:131` (per body) and `:143` (per collider);
  - `.Requests.cs:41` and `.Supply.cs:263`;
  - the candidate validators.
- The defect predates this story (`3462ad83`, `9a8ffa2a`). The battery classes only changed the collection history enough to expose it.

**Fix, by coordinator ruling** ("Decided 21 Dec 2026 by the coordinator under owner delegation": one rule for every closed-set validity check). Candidate `2a7278ac`:
- `ClosedSet.IsDefined<TEnum>` (Abstractions, namespace `CuriousContraptions.Gpu`) is `Array.IndexOf` over a static readonly `Enum.GetValues<TEnum>()` table, built once per enum. The table is strongly held, allocates nothing after first use, and uses no reflection per call.
- All 184 `Enum.IsDefined` calls in 83 production files now use it:
  - Abstractions: 35 files;
  - engine: 35;
  - Bundle: 6;
  - Simulation: 6;
  - Animation.Worker: 1.

  The seven files outside that namespace take a `using ClosedSet = …` alias.
- `[Flags]` check: `ElectricalInputState` and `StateLatchRequest` reach the helper. No call site relies on flag-combination semantics. Both keep exact membership, the semantics of the replaced check.
- Tests (`ClosedSetTests`):
  - contiguous, gapped and `[Flags]` sets;
  - `ItRefusesExactlyWhatTheReplacedCheckRefused`, which checks all 256 raw values against `Enum.IsDefined`;
  - `ATickAndItsCandidateCheckAllocateNoMoreRightAfterAFullCollection`. Defect: enum caches rebuilt after every full collection. Before the fix it failed with 744 against 1,992 B.
  - Architecture guard `NoProductionSourceCallsEnumIsDefined`, with its positive-control theory.
- `AQuietApertureTickAddsNoAllocation` passes with its code unchanged, and every probe is reverted. Its comment is updated below.

**Deferred entries re-checked.**
- "One-time allocation on the first passage candidate check" (240 B) is closed. 240 B is one enum cache rebuild: RuntimeTypeCache 168 + EnumInfo 40 + values array 32. With the fix, the unchanged class run's first check equals the steady check (3,360 = 3,360).
- "Shape-pair dispatch allocation flake" stays mitigated, not explained by this cause. Neither `ShapeRoutes` nor the collision kernels called `Enum.IsDefined`. 24,624 B also does not match the size of the generic-virtual dispatch table below (24 B + n × 48 B gives no whole n).

**Second allocator: the generic-virtual dispatch cache.**
- The full round on `2a7278ac` passed every project except CuriousContraptions.tests: 8,829 passed, 1 failed, 0 skipped. Every other project had 0 failed and 0 skipped (E2eRunner 375, BundleElements 338, Coverage 135, WorkerAotGuard 17).
- The failure was the new `ATickAndItsCandidateCheckAllocateNoMoreRightAfterAFullCollection`. Its candidate check measured 9,576 B against a steady 3,360 B; its tick passed.
- A probe had shown the cause before the round. After a forced compacting full collection, the first `ValidateCandidate` allocated one 6,216 B `GenericCache<VirtualDispatchHelpers.VirtualResolutionData, IntPtr>.Entry[]`. That array is the runtime's generic-virtual dispatch cache, which a collection discards and the next generic virtual call rebuilds.
- The extra followed whichever scene ran first, so it depends on process history, as the enum cache did.
- Trigger: `ThenBy`, and a projection after an ordering, dispatch generic virtual methods (`CreateOrderedEnumerable<TKey>`, `Iterator<T>.Select<TResult>`). The check orders its contact-work pairs with `OrderBy(...).ThenBy(...)` in `ReadContactWorks`.
- I stopped and reported, under the stop rule.
- The coordinator chose (a): "Decided 21 Dec 2026 by the coordinator under owner delegation": remove the generic-virtual LINQ from the per-tick and per-check paths, keep each order identical, pin it with order tests, and leave admission-only code alone.

**Fix (candidate `d5884c76`).** Six reads on the per-tick or per-check path now fill a plain array and `Array.Sort` it with a static comparison. Each gives the same total order: the primary key first, then the secondary keys.
- `PhysicsGpuAbi.ReadContactWorks` (the check and the device): work slot, target, then policy.
- `ReadCaptures` and `ReadResidences` (device, per tick): sensor, then body.
- `PhysicalRequestComposition.Compose` (device, per tick): occurrence time, emitter, cause body, cause collider, then target kind, retention and actuator.
- `PhysicsInteractionSnapshot.IntegrityOccurredIn` (device, per tick): observer, number, then other body.
- `ReadPresentation`'s rope guides (device, per tick): guide identity.

Where the old order could tie (equal observer and number, or equal work and target), it fell back to the snapshot's hash order. The added last key (other body, policy) makes the order total without reordering any untied pair. A contact-work tie also breaks the ledger's strict-order rule, which refuses it either way.

The other per-tick LINQ was checked and left in place. None of it dispatches a generic virtual method:
- `SupplyRoute.Resolve`'s array projections and its `Range(...).Where`;
- `ReadPresentation`'s indexed `Select` and `GroupBy`.

Admission-only and compile-time chains are untouched: `UpstreamSources`/`UpstreamStores`, `SupplyTopology`, `NeutralReads`, the compilers and the wire codecs.

The per-tick allocation of these remaining chains belongs to ENGINE-TICK-ALLOCATION.

**Order tests** (`InteractionReadOrderTests`). Each read is fed pairs whose primary keys tie:
- captures and residences, by sensor then body, each level carrying its own state;
- integrity by observer, then number, then other body, with the tick window's two edges excluded;
- contact-work occurrences by work then target, on a two-bumper, two-ball world;
- presentation guides by identity.

The physical-request order was only partly pinned by `RetentionRequestTests` (`SharedResourceRequestsFollowOccurrenceBeforeTargetId` and the retention/actuator kind tie): the emitter key was not (amended in E13, which adds that case).

**The comment, per the coordinator's ruling.** The comment at `SensorVolumeTests.cs:961–963` now states the established cause: the enum cache rebuilt after a collection. The test's code is unchanged.

**Authoritative full round on `d5884c76`.** Normal tiering, no env overrides. SDK 10.0.403, Node 26.12.1. HEAD `d5884c76`, status clean before and after.
- Builds: playtest, solution and web, each 0 warnings and 0 errors.
- Tests, all with Failed 0 and Skipped 0:
  - CuriousContraptions.tests: 8,834 passed (14 m 58 s);
  - E2eRunner.Tests: 375;
  - BundleElements.Tests: 338;
  - Coverage.Tests: 135;
  - WorkerAotGuard.Tests: 17.
- The round ran from 06:28:54Z to 06:45:42Z.
- Registration (CheckStagedTests): exit 0, 14 self-check cases held.
- Maintainability gate: PASS, 0 violations.
- `git diff --check origin/main`: exit 0, no output.
- origin/main is still `c0dd3803`.
- Not pushed. Fresh blind and informed reviews follow.

**Process slips.**
- Three edits to `WorkshopPhysicsEngine.Sharing.cs` during G2 were written without a prior Anvil call; later edits were validated.
- One probe-only edit to `SensorVolumeTests.cs` was also written before its validation. All the probes were reverted (sha256 `0848f9f0…` matched HEAD) before the ruled comment edit in `d5884c76`.

## E13 Review repair of `1e2c4c25`

21 December 2026. The blind and informed reviews both returned Fail on `1e2c4c25`. Every finding was repaired in one round, by the coordinator's rulings ("Decided 21 Dec 2026 by the coordinator under owner delegation"). Code candidate: `e68001ff`.

**H1. An Unlimited source failed the candidate check on its first paying tick.** `AccountsFor` required the balance to fall by the debit, and `ValidateElectricalBudget` bounded the debit by min(balance, grant) with a balance of 0.
- Fix: both validators follow the source's payment route through the frozen `ElectricalSourcePayments` table, the one `SourcePayment` uses. `ElectricalSourcePaymentRoute` gains `Bound` (balance and allowance for a source that holds a balance, the allowance alone otherwise; `Offer` uses it) and `BalanceDebit` (the debit and its operations for a balance holder, none otherwise). `ValidateAdvance` also refuses a payment-kind change.
- Test: `MotorTests.AnUnlimitedSourcePaysTheMotorOnEveryCheckedTickAndKeepsItsBalance`, through `WorkshopIntegrationHarness`, so `ValidateCandidate` and `ValidateAdvancedRead` both run. Before the fix it failed at the first probe (`Expected: Applied, Actual: Faulted`, `MotorTests.cs:157`). The law-level cases are in `WorkshopReadTests.ASourceWithoutABalanceIsAdmittedPayingFromItsGrantWithItsBalanceUnchanged`.

**B-L1. Standing-draw debits were not validated.** `ValidateElectricalCredits` now adds each draw's debit to its source's connected-credit sum, and `ReadElectrical` validates every draw record in an allocation-free loop (`ValidateStandingDraw`, shared with `ReadStandingDraws`). Test: `SupplyDemandTests.TheCandidateCheckRefusesAStandingDrawDebitItsSourceDidNotPay` writes twice the paid debit into the draw record and is refused; the unmodified candidate is admitted. Its red state was established by reading, not by a run.

**B-L2. Missing padding after Admit.** `WorkshopGpuDevice`'s Admit inputs pad `DriveStores` with −1 per slot and `StandingDrawRoutes` with false per draw. Test: `MotorTests.AfterAdmissionEveryDriveSlotAnswersUnsupplied`.

**B-L3. Store-route rules at the engine boundary.**
- The one-store-per-drive and store-route-target rules are typed refusals, `SupplyTopologyRefusal.DriveStores` and `StoreRouteTarget`, in `SupplyTopology.Validate`. Deviation from the ruling's named location (`CompiledSupplyGraph`'s constructor): the editor builds `SupplyTopology` without a `CompiledSupplyGraph`, while `CompiledSupplyGraph` builds it on every path, the wire decode included, so the one rule in `SupplyTopology` covers both.
- `CompiledSupplyGraph` no longer rewraps topology refusals as `ArgumentException`; they propagate typed, except `NonmonotoneFeedback`, which keeps the graph's S5 message. `SupplyControlPortRouteTests.NodeKindsAdmitOnlyTheirEdges(compiled: true)` and `PoweredGateTests.SceneAdmissionRejectsMalformedGraphNodesAndEdges` now assert `InvalidConnection` instead of the untyped message.
- `AdmitStandingDraws` refuses, typed `UnreachableSource`, a binding whose source is not upstream of its route.
- `WorkshopSupplyCompiler.Compile` maps the refusals for the editor and the compiler: `DriveStores` to `PowerInputSupplied`, `StoreRouteTarget` to `StoreRouteTarget`, `UnreachableSource` to `InvalidConnection`. `WorkshopSupplyCompiler.ValidateStoreRoutes` and `ISupplyTopology.UpstreamStores` (added in G1, now unused) are deleted.
- Tests: `SupplyDemandTests.AdmissionRefusesTwoStoresOnOneDriveAndADrawBoundToASourceItCannotReach` (a graph admitted directly, as the decode admits it, with two stores on one drive, and a draw bound to a non-upstream source, with the reachable source as the control); R1's store-route cases now assert the typed topology refusal.
- No shipped part declares a store node, so the editor arms of the mapping are covered by reading.

**I-L1. D10 and E12 misstated the full-shot mechanism.** Both now say: airflow and capture reservations are debited in full at L8; a full shot reserves the whole balance only for the substep it is admitted, and only its work is charged; every reservation is cleared at the next substep's `Open` (`LedgerProvision.Open`), so a shortfall lasts at most one substep. E12's W2 paragraph is amended in place. The W2 acceptance row now names a jet's reservation. SD5's comment says "spending part of it".

**I-L2. Records.**
- Totals are now solution totals. The round on `d5884c76` was 9,699/0/0 (CuriousContraptions.tests 8,834 + E2eRunner 375 + BundleElements 338 + Coverage 135 + WorkerAotGuard 17); TODO.md and sprint-status said 8,834, the one project.
- The documented scoped registration filter (`docs/delivery-workflow.md#new-package-registration-check`) ran on `e68001ff`, below.
- `git show 247dcc0a -- CuriousContraptions.tests/PoweredGateTests.cs` confirms the three PoweredGate re-qualification tests got signature-only edits in `247dcc0a`: each `TickControlComposition.Compose` call gained the `PlacedParts.InitialStores(...)` argument, and their assertions are unchanged.

**B-L3/I-L3. Guard roots.** `ProductionSourceRoots` (tests) is the one shipping-root list: engine, ui, elements, schemas, the five Abstractions projects, Animation, Animation.Worker, Bundle, Core, FlatBuffers, Simulation, web and 2dog, with the shared build-output rule. `ClosedSetTests.NoProductionSourceCallsEnumIsDefined` and `TypedTransportCommandTests.TheRawStallFlagAndMemoryChannelAreGoneFromProduction` both read it, and neither skips a missing root. `WorkshopFormatTests.SourceTrees` stays separate: its format-word scan reads its own file set (tools included, some projects top-level only) against a per-path allowlist.

**I-L4.** `ClosedSetTests.ATickAndItsCandidateCheckAllocateNoMoreRightAfterAFullCollection` moved, unchanged in name and body, to `PostCollectionAllocationTests`. Its failure note names both defects: enum member tables rebuilt after a collection, and the generic-virtual dispatch cache rebuilt by the check's first generic virtual call.

**I-L5. Request order.** `RetentionRequestTests.EqualTimeRequestsFollowTheirEmitterBeforeTheirTarget` (both declaration orders): two equal-time occurrences from emitters 1 and 2 on actuators 100 and 1; emitter order wins over target order. A cause-body or collider tie is not reachable in the composition: requests from one emitter at one time latch that emitter's one occurrence, so their causes are equal and the target keys decide. E12's "already pinned" wording is corrected.

**I-L6.** `AStoreNodeJoinsItsDrivesPayerSetOnlyWhileItsStoreIsPayable` asserts `SupplyRoutes.Powered` true for the payable store and false at dust, and adds the inert case (capacity 0: no store payer, unpowered).

**Authoritative full round on `e68001ff`.** Normal tiering, no env overrides. SDK 10.0.403, Node 26.12.1. HEAD `e68001ff`; the working tree held only these records' uncommitted edits.
- Builds: playtest, solution and web, each 0 warnings and 0 errors; compiler logs in the scratch gate directory.
- Tests, all Failed 0 and Skipped 0: CuriousContraptions.tests 8,841 (14 m 55 s), E2eRunner.Tests 375, BundleElements.Tests 338, Coverage.Tests 135, WorkerAotGuard.Tests 17. Solution total 9,706/0/0 (+7: the seven new cases above).
- The round ran from 07:53:42Z to 08:11:20Z.
- Scoped registration filter: exit 0, 1,066/0/0 (CuriousContraptions.tests 653, E2eRunner 97, BundleElements 212, Coverage 87, WorkerAotGuard 17).
- Registration self-check (CheckStagedTests): exit 0, 14 cases held. Pre-commit hook on `e68001ff`: 154/0/0.
- Maintainability gate: PASS, 0 violations. `git diff --check origin/main`: exit 0, no output.
- origin/main is still `c0dd3803`. Not pushed. Contract and sprint-status stay at review.

**Process slip.** The E13 entry was written with one sentence (the `WorkshopFormatTests.SourceTrees` line) changed from the text Anvil validated; Anvil validated the written entry afterwards.

## E14 Final repair: comments and the sole-source draw rule

21 December 2026. Both re-reviews of `e68001ff` passed the E13 findings. One Low (N1, informed reviewer) and one observation (blind reviewer), now a ruling, remained; both are repaired in `53c47580`, by the coordinator's rulings ("Decided 21 Dec 2026 by the coordinator under owner delegation").

**N1. Comments and records.**
- The compiler's refusal arm (`WorkshopSupplyCompiler.cs:51-53`) now says `SupplyTopology` never raises the standing-draw refusal: binding admission (`CompiledSupplyGraph.AdmitStandingDraws`) does, and the arm exists only so the switch is exhaustive. The "editor binds…" claim is deleted.
- The `CompiledSupplyGraph` constructor comment (`SupplyRoute.cs:154`) and E13's B-L3 line both add "except `NonmonotoneFeedback`, which keeps the graph's S5 message".

**The engine boundary enforces the sole-source draw rule.** Before, only `WorkshopSupplyCompiler.StandingDrawBindings` refused a standing draw that two sources reach; `AdmitStandingDraws` checked only that the bound source was upstream, so a hand-built or decoded graph could bill A while B powered the route.
- `AdmitStandingDraws` now requires `UpstreamSources(route)` to be exactly the bound source. Anything else is refused.
- `UnreachableSource` did not fit the two-source case, so it is renamed `SupplyTopologyRefusal.StandingDrawSource`: a binding whose source is not the one source its consumer's route reaches (no PowerIn path from it, or a second source on the route). One rule and one reason cover both cases. The name was introduced in E13 and never published.
- The compiler maps it to `PowerInputSupplied`, the rejection `StandingDrawBindings` gives a draw two sources reach.
- The compiler derives the binding and admission validates it: derivation and validation, not two rules for one behaviour.
- Test: `SupplyDemandTests.AdmissionRefusesTwoStoresOnOneDriveAndADrawNotBoundToItsRoutesOneSource` (renamed from `…ADrawBoundToASourceItCannotReach`). A draw reached by two sources through one contact, bound to either source, is refused; the single-source case (a source on the other branch refused, the feeding source admitted) is the control. The red state was established by reading: the old upstream-membership check admits both two-source bindings.
- The contract's file rows for `SupplyServices.cs` and `SupplyRoute.cs` now name `StandingDrawSource` and the sole-source rule. E13's lines keep the old name as history.

**Authoritative full round on `53c47580`.** Normal tiering, no env overrides. SDK 10.0.403, Node 26.12.1. HEAD `53c47580` before and after; `git status --porcelain` empty before and after.
- Builds: playtest, solution and web, each 0 warnings and 0 errors; compiler logs in the scratch gate directory.
- Tests, all Failed 0 and Skipped 0: CuriousContraptions.tests 8,841 (14 m 59 s), E2eRunner.Tests 375, BundleElements.Tests 338, Coverage.Tests 135, WorkerAotGuard.Tests 17. Solution total 9,706/0/0 (unchanged: the new cases extend an existing fact).
- The round ran from 08:29:41Z to 08:47:23Z.
- Scoped registration filter: exit 0, 1,066/0/0 (CuriousContraptions.tests 653, E2eRunner 97, BundleElements 212, Coverage 87, WorkerAotGuard 17).
- Registration self-check (CheckStagedTests): exit 0, 14 cases held. Pre-commit hook on `53c47580`: 154/0/0.
- Maintainability gate: PASS, 0 violations. `git diff --check origin/main`: exit 0, no output.
- origin/main is still `c0dd3803`. Not pushed. Contract and sprint-status stay at review.

## E15 Publication receipt (21 December 2026)

- **Approval.** SnapshotApproval on `4798e3705d2c05b8bbf48645c9faed0bb5b84012` from the informed reviewer, on code candidate `53c47580`; the blind reviewer also passed. The proof is the full round on `53c47580` (E14: solution total 9,706/0/0, registration filter 1,066/0/0).
- **Before.** `git ls-remote origin main`: `c0dd380395d718c19b5d682dcc1f2b3f9ebea39f`.
- **Ancestry.** `c0dd3803` is an ancestor of `4798e370`: check passed.
- **Push.** The coordinator pushed by fast-forward, `c0dd3803..4798e370`, exit 0.
- **After.** `git ls-remote origin main`: `4798e3705d2c05b8bbf48645c9faed0bb5b84012`.
- Remote CI build, Pages artifact and deployment are unverified (owner, 29 October).
- Browser qualification is pending until post-catalogue E2E.
- Contract and sprint-status set to done; the engine stories index row 7 is Done. The publish token passes to ENGINE-CAPABILITY-INSTANCES A.

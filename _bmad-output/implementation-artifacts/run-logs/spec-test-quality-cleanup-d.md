# Run log: test-quality-cleanup, sub-slice D

Append-only run log of [the contract](../spec-test-quality-cleanup-d.md).

## E1 — entry and session environment (19 December 2026, implementation owner)

- Worktree `.claude/worktrees/lane-tqc-b`, branch `tqc-d`, at `1571fbb9` (origin/main); clean at entry.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): node v26.12.1; dotnet 10.0.403; `wasm-tools` 10.0.114/10.0.100; restore exit 0 (`.tools/tqc-d-evidence/session-env.log`).
- Render: `uv run --no-cache _bmad/scripts/render_skill.py` printed `_bmad/render/bmad-build-auto/lane-tqc-b-a66e6c3129d9/509f52a5f7b61ffeaafe/workflow.md`. Its review step is the coordinator's.
- `--bmad-check --route Auto` at entry: exit 0, structural findings 0; semantic conditions blind-hunter, edge-case-hunter, intent-alignment (engine tier, first pass) (`.tools/tqc-d-evidence/bmad-check-start.log`).
- Policy read: AGENTS.md, `docs/testing-guidance.md`, the loop protocol, the role cards, the project engineering contract (E7, E8, E9), `deferred-work.md` (`#test-quality-cleanup`, `#row-kernel-uncovered-cases`), C's contract and run log head, `tests-behaviour-not-replicated-values` (owner, 16 December 2026).

## E2 — scope inventory

- ENGINE-ROW-KERNEL is `1fe05518..9a8ffa2a`. `git diff --diff-filter=M --name-only 1fe05518 9a8ffa2a -- CuriousContraptions.tests 'tools/*Tests*'` lists 77 modified test files (A's record says 78; its list, `plan-modified-file-methods.txt`, has 207 members and omits the tools test files and several deletion-only hunks).
- Re-derived map: each modified file's `git diff -U0` new-side lines mapped to their enclosing member in the `9a8ffa2a` text; union with A's list, 359 members; at HEAD 247 are `[Fact]`/`[Theory]` methods, 110 helpers or gone, 2 in the `LawScene.Airflow` partial (helpers). Of the 247, 28 were changed again after `9a8ffa2a` (by A, B, C or other slices reviewed under 24ag); 219 were not.
- Gone: `WorkshopPhysicsLawRecoveryTests.ObliqueSinglePointRecoverySeparatesStaticAndDynamicSupportsAtTheSamePhysicalRate`, deleted by `initial-overlap-refusal` (`fcb52bda`; its contract, D2, restored the dynamic-support rows of `TheSameObliquePairHasTheSameIntermediateSeparationAtEveryCadence`).
- Audit: three read-only audit agents, one per disjoint class set (chunk 1 ContactWork, Cannon, FiniteWork, bumper, airflow rotary; chunk 2 drives, actuators, latches, wire and refusals; chunk 3 supply, airflow, law classes, tools), each applying the reviewer checklist to its methods and returning a disposition per method.

## E3 — predictions before the first run

### P1 — `LinearPusherTests.ObstructionStopsTheHeadAndReportsBlockedWhileAnAdjacentWallDoesNot` (the `:4617` Linear pusher case)

- Observable: the held push at the wall, mean |motor impulse| × 480 s⁻¹ over ticks 240-360.
- Commanded speed at the wall (q = 0.4 m, 0.6 m short of the 1 m stroke): min(`speed`, √(2a × 0.6 m)) = 1.5 m/s (a = 12, √14.4 = 3.79) and 4 m/s (a = 30, √36 = 6).
- Grant per substep: min(rated × h, 120 W × h); rated = min(F, P/v)(v + ε_v).
  - (40 N, 1.5 m/s): 60.004 W granted whole; cap min(40 N, 60.004 W ÷ 1.5001 m/s) = 40 N. Predicted 40 N; defect (a fixed 0.8 share of `force`) 32 N; ±4 N.
  - (100 N, 1.5 m/s): 150 W asked, 120 W granted; cap 120 ÷ 1.5001 = 80.0 N. Predicted 80 N; defect (on-or-off supply, whole force) 100 N; ±4 N.
  - (100 N, 4 m/s): 400 W asked, 120 W granted; cap 120 ÷ 4.0001 = 30.0 N. Predicted 30 N; defect 100 N; ±4 N.
- Held coordinate 0.40 m ± 0.02 m on every tick of the window in each row; stalled work under max(0.01 × push × speed × 1 s, push × 0.04 m) = 1.6 J, 3.2 J, 1.2 J.
- Observed (first attempt, `.tools/tqc-d-evidence/own-test-1.log`, 30 LinearPusherTests passed): held push 40.00, 79.99, 30.00 N; all inside. Prediction held.

## E4 — audit dispositions

- Chunk 1 (69 methods): 30 findings. Main kinds: `ContactKick.Of`/`AssertUnsuppliedLedger` restating the kick formula (ContactWorkInstance, WorkshopPhysicsEngine, EnergyStoreContract, EventRingConsumer); `DriveLedger.DriveResidual` constants (Cannon, FiniteWorkResponse, FiniteWorkGeometry); the FiniteWorkResponse `Shot` oracle and one tautology; `FiniteWorkAdmission.TargetSpeedFloor` and `StorePayable.MinimumPayable` as inputs; a per-substep model loop in RotaryAirflowRuntime; duplicated tests and rows; FiniteWorkGeometry's rebound bound admitting a 100 % gain (charge m·v² read as KE).
- Chunk 2 (87 methods): 22 findings. Motor `DriveTorque` grant formula and a travel band wider than its defect gap; `RevoluteRows.SubstepSeconds`/`DriveImpulseLimit`; a `DriveSlots` layout count; `DeclaredPrismaticDriveTests` `Grant`/diagnostics-key allowance; `PrismaticRetentionTests` one-sided `AtPowerCap`, `RequireClosedRoutes` stand-ins and a misnamed refusal test; missing failure notes; stale notes and names; `InteractionTargetTests` writing targets into admitted bytes.
- Chunk 3 (101 methods): 70 findings. Production constants (`ContactSlop`, `SpeedClamp`, `SubstepSeconds`, `MinimumHalfExtent`, `PushSpeed`, `LossBound`, `Residual`, hollow `MinimumWall`/`FullSweep`); ULP-justified tolerances; an obsolete soft-bias `.012` bound that could not fail; kernel-call tests a Run reaches; row-family reads as outcomes; duplicates of admission-minima rows and of gate sweeps; one-body reverse rows; the airflow `ShaftBrake`/`JetWork` oracle.
- Passes: chunk 1 39, chunk 2 65, chunk 3 31. The full per-method tables are the three audit hand-backs, summarised per fix in E5.

## E5 — chunk predictions before the build

### Chunk 1b (Cannon, FiniteWorkResponse, FiniteWorkGeometry, RotaryAirflowRuntime)

- Cannon shot: `ShotImpulse` 9.5 N·s (114 J ÷ 12 m/s), `ShotCharge` 90.25 J (λ²/m, 1 kg ball), ±2 % = 1.8 J (defects: KE charge 45.1 J; full drain 114 J).
- FiniteWorkResponse `PaidRelease`: speeds Free 3.75, Carrier +3.75/−1.875, Coupled 1.875/1.875, Capped 12 m/s (±0.01); debit λ_obs·v_rel = 14.06, 21.09, 7.03, 36 J (±0.005); Approaching −0.9917 m/s ±0.004 with debit 0 and Energy exactly 1 J; `Released == LastDebit` exactly.
- `TautTether` slack: 3.75 m/s, Released 14.06 J. `MovingRotating`: λ_obs 3.75 N·s, debit 21.53 J offset, 21.09 J centred. `EligibleIncomingCap` 11 m/s: debit 12 J, Energy 33 J. `ContactPaysForPayloadSpin`: debit = 2 × kinetic ± 0.01 J (7.03 J frictionless, 5.04 J with friction).
- FiniteWorkGeometry `RotatedMaterial`: Released 14.06 J; `ReleasedPayloadRebounds`: ½|v|² ≤ ½·Released + 0.005 J (7.03 J in flight, 4.5 J after the rebound).
- RotaryAirflowRuntime `TwoLoaded…`: paid ∈ [0.98, 1.02] × the trapezoidal shaft work from observed ω (predicted 8.83 J against 8.78 J, +0.6 %). Risk: no prior engine reading of this relation.

### Chunk 2 (Motor, RevoluteDrive, DeclaredPrismaticDrive, LinearPusher HeadTransfers, PrismaticRetention, ReverseTransmissionState, RunControlTable, Conveyor)

- Motor: τ_g literals 19.9997 / 10 / 6 N·m; ramp tick counts unchanged (2, 5, 3, 11); 20 rad/s travel 19.24 rad ±0.25 (defect 19.77 rad); 6 rad/s 5.98 rad ±0.12.
- RevoluteDrive: literal h = 1/480 s; `TheEngineRefusesAClosedSupplySlot…` reads `Supplied` false then true.
- DeclaredPrismaticDrive: per-tick work ≤ 0.2000 J (synthetic, A) and 0.1000 J (B) + 0.005 J, no shortfall term (defect: effort-cap work 0.213 / 0.133 J). Risk: any tick with a nonzero shortfall now fails; that is a finding, not a bound to widen. Powered gate peak ∈ [2.744, 2.801] m/s.
- PrismaticRetention: `AtPowerCap` two-sided ±1 % (implementer, decision); reuse rows' compression > 0.05 m and > 0.0375 m (predicted ≈ 0.1 and 0.075 m).
- Conveyor unpowered rows: Motor work and Battery debit exactly 0 on the disabled-Battery row.
- InteractionTarget: both named-target controls now declare the target (`TargetSelector.Named`) through a scoped Bumper or Switch declaration; the compiled `Targets` read `NamedBody` with body 2 or 1; observables unchanged.

### Chunk 1a (ContactWorkInstance, WorkshopPhysicsEngine, EnergyStoreContract, EventRingConsumer; `ContactKick` deleted)

- Leave speed from the read of the hit's tick plus g·(3 − s)/480; charge relation m·v_leave·(v_leave − e·v_approach) within 2 %, e = 0.55 (Basketball on Bumper) or 0.14 (Bowling); impulse relation debit·8 ÷ v_leave ≈ the balance bought from, within 2 %; unsupplied conservation walk within 1 mJ per tick.
- `SmallTarget…`: paid ≈ Σ m·v_y² = 0.0156 J (defects 0, 0.0078, 0.031 J). `StrengthEight…`: approach 3.16 m/s, leave 8 ± 0.08 m/s, debit 50.1 J (defects 30.5, 64 J). `APartiallyAffordableBoost…`: kick 1 leave 2.89 m/s, debit 23.1 J; kick 2 ≈ 1.68 m/s, ≈ 8.6 J. `ExposedCap…`: light 55.3 J at 8 m/s; heavy leave 2.28 m/s, 18.2 J. `APartlySpent…`: debit ≈ 1.06e-4 J. `HeavyPayload…`: leave 2.35–3.17 m/s, debit 18.8–25.4 J. `ContactDischarge…`: leave 4.02 m/s, ≈ 50 J against a 400 J reservoir. `TheBumperRuns…`: hits 50.1, 10.5, 1.57 J, leaves 8, 6.04, 3.69 m/s.
- Risk: the harness read's tick numbering against the event ordinal (`Assert.Single` fails loudly if they differ).

### Chunk 3b (ElectricalSupply, FiniteEnergyBalance, Fan, AirflowSupply, AirflowRuntime, Windmill, StateLatch, ClippedExtrusion, RigidMass, CompoundMass, ContactBlock)

- Pure balance arithmetic: `LossBound` replaced by exact or 1e-8·E bounds (each debit Sterbenz-exact; defect one bulk ULP ≥ 2e-8·E); `FiniteEnergyBalanceTests` exact at every step (dyadic inputs). `FiniteEnergyBalance.LossBound` then had no caller and is deleted (production, dead code).
- Grants: 1200 W source 10 J per tick (defect: budget split over both lanes 5 J); Fan 1000 jets 400 J paid of [300, 401], velocity [0.025, 0.04] m/s (defect 0.0083 m/s).
- Airflow release: shot [0.03, 0.05] J (0.04 J), split ratio W2/W1 ∈ [1.5, 2.5] (2), W1 + W2 = 0.1 − shot ± 0.005 J, m·v·u = W within 1 mJ per cargo; TheTicksCharge energy [0.05, 0.07] J, supplied [0.01, 0.03] J.
- AirflowRuntime (I 0.02 kg·m², ω₀ 4 rad/s): first-tick work [0.024, 0.056] J (0.040 J; defects: same-substep pay 0.073 J, pay at rating 0.14 J); total [0.11, 0.16] J (0.137 J); two sources [0.11, 0.16] shared, [0.23, 0.32] coupled; equal shares within 0.01 J; flow-speed split sum [0.07, 0.09] J, ratio [1.5, 2.5].
- Windmill backdrive [6.5, 12] rad/s (9.86); opposing sources one Fact, active |debit − W| ≤ 0.25·W, inactive exactly 0.
- ClippedExtrusion resting ±1/512 m; ContactBlock rest height ±1/512 m, drift ≤ 2 mm per tick from the 4 s pose (§7 Creep, gameplay bound), turn × max(r, 0.1) ≤ 2 mm.
- Owner-side edits after the chunk: Fan's two transaction counts (1000) replaced by "paid" (each store's charge is asserted); StateLatch's contact-node count (2) deleted (the `Single` lookups need one per latch); WorkshopPhysicsEngine HeavyPayload's Paid ⇔ debit > 0 loop deleted (production sets the effect from the debit, so it could not fail).

### Chunk 3a (law classes, Weight, Trampoline, InitialOverlapAdmission)

- Law: zero-moment control admits a frame at 2⁻³² kg·m²; overshoot guard spin ≤ 128 rad/s (defect Wz = 200); slop-band edge: band rows after = before ± 0.01 m/s (−0.02), deep rows after ∈ [−0.01, 0.05] m/s (≈ 0), tensile ΔVy ≥ −0.002 (defect −5.15e-3); curved-sides |Δω_y| ≤ 0.07·Δω_z (defect 0.152).
- Cylinder: `SlopEnergy` m·g·2e-4; deep off-centre rim penetration ≤ 25 mm (≤ 7 mm); boundaries at 1/16, 1/512 and 16 m admitted, their neighbours refused.
- Weight: side-rolling centre at BenchY + r ± 1/512 m (defect 11.6 mm low), creep ≤ 2 mm.
- Restitution: flat-drop ratio bands without 2⁻²⁰; partially unloading face: gap-0 rise > +0.25 m/s (Δv ≈ 0.56), tensile ≥ −0.01, gap-0.1 face within ±0.001 m/s and 20 ± 0.0032 rad/s; the two reviewer reproducers run first inside the seeded drop test.
- Hollow: clear row |v − (0, −0.1, 0)| ≤ 0.01 m/s; contact row Vy > −0.05 (≈ −0.002 to −0.006), |ω| > 0.01 (0.02–0.04 rad/s); resting 1/512 m, speed < 0.01; four InitialOverlap placement rows (crossing refused `InitialInterpenetration`, 1 mm above admitted).
- Prismatic: the moving tilted pair with anisotropic moments, momentum within 0.01; compound frames spin ≤ 0.15/(2√3·|TileHalf|).
- Recovery: 30 mm sphere rows, per-tick rise ≤ 1.5·v_push·T (defect 3.6·v_push·T), launch ≤ r + 0.4 mm, floor ≥ r − depth − 1/512 m, rest speed < 0.01, spin < 0.02.
- Left by the chunk: `AReorientingAnisotropicBox`'s allowance (its 9.81 × 2e-4 term; replacement not predictable, below).

### Deletions and their covers (lines at the candidate)

| Deleted test, row or assertion | Cover | Defect both catch |
|---|---|---|
| `ContactWorkInstanceTests.StrengthEndpointsHoldAnEmptyAndAFourHundredJouleStore` | `ContactWorkInstanceTests.TheCompiledStoreHoldsTheDeclaredPreload` rows 0f and 20f (`:95`, `:97`, asserting `:104`), same `Drop(ball, 4.5, s)` compile | a strength endpoint compiled to the wrong store (not 0 J, not 400 J) |
| `ContactWorkInstanceTests.StrengthZeroIsAnEmptyStoreWhoseContactsAreUnpaid` | `WorkshopPhysicsEngineTests.AStrengthZeroBumpersEmptyStoreIsPassiveAndNeverFaults` (`:368-370`), same construction and three assertions | an empty store paying a contact |
| `ContactWorkInstanceTests.ExposedCapContactsUseTheFiniteStore…` row `(true, 0f)` | row `(false, 0f)` (`:273-274`) and the strength-0 test above | a strength-0 cap contact paid or pulsed |
| `WorkshopPhysicsEngineTests.TargetLimitedPayoutRetainsTheUnspentBalance` | `ContactWorkInstanceTests.StrengthEightLaunchesTheBallPaidAtTheTargetSpeedAndTheLedgerCloses` (same ball at 4.5 m, default strength-8 Bumper, 2 s; its approach assertion merged in) | the payout not limited by the target, or the unspent balance lost |
| `WorkshopPhysicsEngineTests.HeavyPayloadTakesAPartialKick…` row `6` | `ContactWorkInstanceTests.APartiallyAffordableBoostKeepsTheRestOfTheBalanceForALaterContact` (Bowling ball at 6 m, strength 8, 4 s) | a partial kick emptying the store; no later paid contact |
| `WorkshopPhysicsEngineTests.HeavyPayload…`'s Paid ⇔ debit > 0 loop | none needed: production sets the effect from the debit (`WorkshopPhysicsEngine.RowLedger.cs:141`), so the check could not fail | — |
| `EnergyStoreContractTests.InvalidStoreAmountsAreRefusedAtAdmission` rows (−1,0,1), (NaN,0,1) | `ReleaseAdmissionTests.cs:111-112`, typed reasons, same `EnergyStoreDeclaration.Validate` | a negative or non-finite capacity admitted |
| rows (1,−1,1), (1,2,1), (1,∞,1) | `ReleaseAdmissionTests.cs:126-129`, typed reasons, the same initial-energy rule through scene admission | an initial energy outside [0, capacity] admitted |
| `WindmillIntegrationTests.OpposingSourcesPayTheirOwnWork…` rows `(true,false)`, `(false,true)` | `WindmillIntegrationTests.cs:48` (unpowered Fan, work 0) and `:123` (blocked Fan, work 0); the rows could not fail (the rear never paid in any row) | a disabled or blocked branch paying |
| `ClippedExtrusionTests` cut 0 / 0.1 refusals | `ColliderAdmissionMinimaTests.cs:162-163`, the same refusal at its boundary through scene admission | an exposure reference below the floor admitted |
| `RigidMassPropertiesTests.ThinBox…`'s ratio ≥ 2²⁵ | `RigidMassPropertiesTests.cs:48`, `AssertMoment(Y, 2s²/3)` | the small principal moment lost to a summed moment |
| `CompoundMassAndRollingTests` rows `BitDecrement(1/32)`, `BitIncrement(16)`, `BitDecrement(1/512)` | `ColliderAdmissionMinimaTests.cs:49`, `RigidMassPropertiesTests.cs:84`, `ColliderAdmissionMinimaTests.cs:80` | a predecessor of a floor or ceiling admitted |
| `StateLatchTests`' prismatic index and contact-node count | the gate outcomes `both[plain]` false, `both[A]` true, `both[B]` false (`:462`); the per-latch `Single` lookups | a misrouted slot |
| `FanIntegrationTests`' 1000-transaction counts | each store's own charge, 0.009–0.011 J (`:234`), and the source's 10 J debit | a jet not charged |
| `WorkshopPhysicsLawTests.AnIncomingEdgeInTheSlopBand…` row `(false, −.04, 0)` | row `(false, .04, 0)`, its mirror in a mirror-symmetric scene | the face arrested as a whole |
| `WorkshopPhysicsLawTests.TheEndOfSubstepGuard…Overshoot` lane 0 | `TheMidSubstepClampZeroesANonFiniteVelocityWithoutTouchingTheFiniteOne` (`:1645-1652`) | a NaN linear velocity kept |
| `WorkshopPhysicsLawCylinderTests.DeadCylinderBoxRimRegression…`'s sweep | `FreshSeedDropsKeepIslandEnergy`'s Gate Dead box control (seed 91000, 200 cases, same `Holds`) | island-energy gain on the dead box rim |
| `WorkshopPhysicsLawCylinderTests.DropsOntoALyingCylinderKeepIslandEnergyAsBoxesOntoABoxDo` and `DropFailures` | `FreshSeedDropsKeepIslandEnergy`'s Gate classes CylinderOntoBox, BoxOntoCylinder, CylinderOntoLyingCylinder and the box control | island-energy gain on a lying cylinder (the spinless seed-77 drops are not kept) |
| `WorkshopPhysicsLawRestitutionTests.TheReviewerStackReproducers…` (2 rows) | the same two poses as fixed cases inside `BoxesDroppedOnARestingDynamicBox…` (`:475`, `:492`), same `StackReading` | a stack gaining energy |
| `WorkshopPhysicsLawHollowTests.AHollowColliderAtItsDeclaredBoundaryIsAdmitted` tube bore, tube wall, frustum wall rows | `ColliderAdmissionMinimaTests.cs:60`, `:62`, `:70` | a hollow floor refused |
| `WorkshopPhysicsLawHollowTests.TiltedThinPartnersCrossTheMinimumWallBetweenVertices` | four `InitialOverlapAdmissionTests` placement rows (crossing refused `InitialInterpenetration`, 1 mm above admitted) | a crossing pose admitted, or a clear pose refused |
| `WorkshopPhysicsLawPrismaticTests.AnIsolatedAnisotropicRowAppliesBothCurrentFrameReactions` | `AMovingTiltedPairPreservesReactionMomentumAndBoundedTotalEnergy` with anisotropic moments (`:131-132`) | a stale-frame reaction breaking angular momentum |
| `WorkshopPhysicsLawPrismaticTests.ASprungBodyHeldByItsLockRows…` reverse row | none needed: one dynamic body against a static support, so order cannot reach the outcome | — |
| `WorkshopPhysicsLawRecoveryTests.RecoveryCrossesThePhysicalRateCapContinuouslyAtItsDerivedDepth` (3 rows) | the 30 mm rows of `DeepContactsRecoverAtMostThePushCapPerTick…` (per-tick rise ≤ 1.5·v_push·T) | recovery faster than the push cap |
| `TrampolineTests.ANearRailDrop…`'s crossing-X range | the over-frame lateral speed bound (`:721`) with the never-passes-outward assertion (`:717`) | a sideways kick at the rail |
| `RevoluteDriveTests`' `DriveImpulse` reads (two) | the same assertions' frozen work (`Work == 0` after the cut) and `|Spin| < oneSubstepSpin` | a drive pushing while unsupplied |
| `DeclaredPrismaticDriveTests.ThePoweredGate…`'s power ∈ [60, 120] W | `:106` (≤ the declared 120 W cap) and `:111` (the opening) | a gate over its power rating, or not opening |

### Disposition of the 122 findings

- Fixed: 110.
- Fixed with a cited gameplay bound, the defect value not predicted (said so in each test): 10. They are `WeightTests.OnItsSide…` creep (§7 Creep); `WorkshopContactBlockTests` drift and turn (§7 Creep); `TrampolineTests.ANearRailDrop…` lateral speed and its 1.005 envelope; the `WorkshopPhysicsLawRestitutionTests.AFlatDrop…` spin; the `WorkshopPhysicsLawCylinderTests.ABoxTumbling…` cap-rim allowance (s_slop); the `WorkshopPhysicsLawHollowTests.ThinWall…` rest speed (§5.3); the `AMovingTiltedPair…` momentum tolerance; the `ReverseTransmissionStateTests` speed band; the `ThePoweredGate…` peak's lower side; and `WindmillIntegrationTests.OpposingSources…`' relative debit bound.
- Rejected with reason: 1. The `EventRingConsumerTests.EachPaidBumperImpactCuesExactlyOnePulse…` bowling row was restored: its partial kicks come closer than the 0.32 s pulse (`BumperElementDeclaration.cs:19`), so it is the only row with overlapping pulses.
- STOP to the coordinator: 1, `WorkshopPhysicsLawTests.AReorientingAnisotropicBoxReceivesNoMoreKineticEnergyThanItsContactWorkDebit`'s allowance (contract, Spec Change Log).
- Not counted as findings: the Hollow class's `MinimumWall` and `FullSweep` scene-geometry inputs (inputs, not expectations or tolerances), and the Friction defect-gap assertion a chunk audit proposed (a centred patch changes the impulse by only 0.13–0.86 of its value, so it shows no gap).
- After the first commit, by the owner on the advisor's review: `SourceStoreInstanceTests.cs:50-51` fixed (a minimal edit to a parallel-lane file; the one ledger allowance 5 × 10⁻⁵ J a tick on both sides, predicted to hold since a tick's f32 rounding is about 10⁻⁶ J); `ANonPositiveOrNonFiniteRadiusWidthOrMassIsRejectedAtomically` renamed `…IsRejectedAtAdmission` (its atomicity check went with the reference world; only historical logs name it).

### Observations

- Build after all chunks (`own-build-2.log`): 0 warnings, 0 errors on the first attempt.
- Affected classes, the 38 changed test classes (`own-test-2.log`): 1,868 passed, 0 failed, on the first attempt. Every new or tightened bound above held on its one predicted attempt; no bound was widened.

## E6 — full local round

- Round 1 (`full-round-1.log`, `CSHARP_STATIC_GATE_BINLOGS` provisioned, env lines at its head: dotnet 10.0.403, wasm-tools, node v26.12.1): compiler-log builds 0 warnings, 0 errors; WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374 passed; `CuriousContraptions.tests` 8,138 passed, 1 failed, 0 skipped (8,139). The failure: `HalfPrecisionGuardTests.GuardNoHalfPrecisionTypeCodecOrLaneRemainsInCodeOrSchemas` matched the word "Half" in a new comment at `WorkshopPhysicsEngineTests.cs:295` ("Half of it, 1.220703125e-4 J, is dust"). Gameplay reading: none; a text guard on a comment. Fix: the comment reworded ("A balance a factor of two below it"). No assertion changed.
- Counts: `CuriousContraptions.tests` 8,139 (baseline 8,158, −19); all projects 8,993 (baseline 9,012, −19).
- Round 2 (`full-round-2.log`, fresh `CSHARP_STATIC_GATE_BINLOGS`, five nonincremental compiler-log builds, 0 warnings, 0 errors): WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, `CuriousContraptions.tests` 8,139; 0 failed, `Skipped: 0` in every project; exit 0.
- First commit `c5bdfe6a` (hook: 151 passed, 0 skipped). On the advisor's review the owner then fixed `SourceStoreInstanceTests.cs:37-51`, renamed the cylinder refusal test and recorded the deletion covers and the disposition (E5), so the candidate changed after handoff: round 3 (`full-round-3.log`, fresh compiler logs, 0 warnings, 0 errors): 17, 131, 332, 374 and 8,139 passed; 0 failed, `Skipped: 0`; exit 0. The SSI prediction held.

## E7 — close

- Candidate: one commit on `tqc-d` over `1571fbb9` (the first commit amended) through the normal hook; not pushed. Counts 8,139 / 8,993 against 8,158 / 9,012 (−19 / −19).
- STOP to the coordinator: `WorkshopPhysicsLawTests.AReorientingAnisotropicBoxReceivesNoMoreKineticEnergyThanItsContactWorkDebit`'s allowance, which no design row gives (contract, Spec Change Log).
- Files shared with the parallel lane `engine-drive-source-settlement`: `WorkshopPhysicsLawTests.cs` and `SourceStoreInstanceTests.cs` (minimal edit); the second lane to publish merges.

## E8 — review-fix batch: predictions before the build (20 December 2026)

Both reviews of `9ea6484d` failed (contract, Review Triage Log). The fixes were made by four fresh implementers on disjoint files plus the owner, edits only; one build and one affected run follow. Each line: defect → predicted value; correct; bound.

### The STOP (ruling I-M2) and the owner's changes (`WorkshopPhysicsLawTests`)
- `AReorientingAnisotropicBoxGainsNoEnergyOverItsFreeTumblingControlFromAnUnpaidContact` (yaw 0/37/90): a kept Push speed, 0.15 m/s on 1 kg → +11.25 mJ over the control; correct ≤ 0 (elastic, frictionless contact, unpaid); bound KE(contact) − KE(control) ≤ 0. Predicted: holds, the elastic bounce under the restitution cap returning at most the control's energy. Risk: the contact changes ω, so the two Runs' gyroscopic steps differ by a fraction of the ~3e-5 J per-substep midpoint error; a positive residue of that size is the gyroscopic STOP case (fallback: the envelope past the window; last resort: the Coordinator exception).
- `AReorientingAnisotropicBoxGainsNoMoreKineticEnergyThanItsStorePaysInOneTick` (yaw 0/37/90): a release in the stale inertia frame → gain above the debit; correct gain = debit less the contact's losses; bound debit + Σ|λ|ε_v (3.0e-4 J) + W_shortfall. Predicted: holds.
- `AnIncomingEdgeInTheSlopBandKeepsItsAllowanceOnABandOrAMixedDepthFace` row (false, −0.04, 0) restored: predicted to hold as its mirror (false, 0.04, 0) does.

### Airflow group (Fan, Windmill, AirflowRuntime, RotaryAirflow)
- Fan Reset ledger restoration: Reset not restoring → 20 J drawn, 0.02 J per store; correct 10 J and 0.01 J; ±0.01 J, ±0.001 J.
- Fan velocity: ¾ grant → 0.025 m/s; correct 0.0333; [0.03, 0.04]. Fan paid work: ¾ grant → 300 J; correct 400 J; [360, 401].
- Windmill 120 W: ¾ grant → ≈ 7.4 rad/s; correct ≈ 9.86; [9, 12].
- Shaft-paid upper bounds (stopping substep's bound × ω_before): shared rotor → 0.1429 J, correct 0.1371, bound 0.139; coupled rotors → 0.2994 J, correct 0.2970, bound 0.2982 (tightest; the deleted ±1 mJ model check held at the baseline).
- RotaryAirflow reaction-pair debit: dropped → 0, doubled → 0.087 J; correct ≈ 0.0435 J; [0.02, 0.065]. Most likely to miss (rests on the h/2 endpoint estimate).
- RotaryAirflow powered `mechanical ≤ Work + 0.005 J` restored; Fan `Debit > 10` restored as a precondition; Fan (SelfContained, false, true) reverse row restored.

### Contact-work group (ContactWorkInstance, WorkshopPhysicsEngine, Cylinder, Restitution)
- Per-occurrence walk `AssertUnsuppliedLedger`: Paid ⇔ debit > 0; Passive only when unpayable (B < capacity × 2⁻¹⁸) or no kick needed; per paid kick (a) leave ≤ 1.01 v_t (defect 9.7 m/s), (b) debit·v_t/v_leave ≤ 1.02 B (defect 227 J vs 64), (c) partial: within 2 % of B (defects B/2, 2.8 B), (d) impacts: charge relation within 2 % (defect +45 % on the 6 m first kick). Predicted kicks, 6 m Bowling drop: leave 2.89, 1.68, 1.24, 1.03, 0.89, 0.79 m/s; debit 23.1, 8.6, 5.0, 3.5, 2.6, 2.1 J. Most likely first failure: (d) on late small kicks (helper leave-speed accuracy ~0.015 m/s needed).
- Cylinder cap-on-plane: rim read → 1 or 2 points; correct 4; exact count per pose.
- Failure notes (SlopEnergy, Slop, flat-drop spin): comments only.

### Prismatic group
- Moving tilted pair: angular momentum about the pair's centre of mass within 2 % of |L₀| = 0.017 kg·m²/s (Physics Core §5.4 by-eye bound).
- Sprung lock rows reverse row restored: anti-restoring spring → ≤ 0 s⁻¹; correct 2 s⁻¹; [1.99, 2.2].
- q/−q shortest arc: long arc → +0.0087 rad over start; correct no rise; bound start + 0.0044 rad every tick.
- PrismaticRetention / LatchSupplyFixture: production constants replaced by cited literals of equal value (0.5 mm §7 Joint Rest Error, 0.01 m/s §5.3); pass/fail unchanged.
- LinearPusher stall detected (5 mm held, 30-tick settle, 120-tick window, guard 120 ticks): stalled drain 60/120/120 J; correct < 0.4 J; bounds 0.6/1.2/1.2 J. Risk: the 4 m/s row's guard.
- StateLatch index-0 precondition restored. DeclaredPrismatic peak power: effort lane read as power cap → ≤ 60 W; correct ≈ 109 W; bound ≥ 85 W (deviation from the requested 60 W, Spec Change Log).

### Weight, ContactBlock, Trampoline
- Trampoline crossing x restored: rail crossing |x| ≥ 0.86 m; correct 0; ±0.43 m. Other changes are failure notes only (creep, drift, turn, lateral).

### Observations, attempt 1
- Build (`own-build-3.log`, incremental test project): 0 warnings, 0 errors.
- Affected classes (`own-test-3.log`, 20 classes): 1,179 passed, 3 failed, 0 skipped. Every implementer prediction held on its first attempt; no bound was widened.
- The 3 failures are the primary STOP reading, the free-tumbling control: KE(contact) − KE(control) = +1.19e-6 J (yaw 0), +1.31e-5 J (yaw 37), +2.41e-6 J (yaw 90), against the bound 0 and the named defect +11.25 mJ: positive at all three yaws and about three decades or more below the defect. No gameplay defect is established; the control cannot isolate the contact at this resolution (its cause is not named). Under ruling I-M2 the next step is the fallback, not a margin.
- Fallback prediction (attempt 2, `AReorientingAnisotropicBoxGainsNoUnpaidEnergyFromItsContact`, Island Energy past the window, 30 ticks): sustained limit 1 kg × 1e-5 J; predicted to fail at a free-flight tick (no contact) with an excess of order 1e-5 J or above, the free-flight gyroscopic midpoint error on 25.5 J (≈ 3e-5 J per substep estimate) no longer cancelled by a control. If so, the unpaid rows go to the labelled Coordinator exception (last resort).

### Observations, attempt 2
- Build (`own-build-4.log`): 0 warnings, 0 errors. `own-test-4.log`: the envelope rows pass at all three yaws (prediction wrong: no sustained excess above 1 kg × 1e-5 J and no transient above 1/128 m over the 30 ticks), the three paid ledger rows pass (prediction held), the three control rows fail as in attempt 1.
- Disposition (ruling I-M2's ladder): the fallback holds, so the control method is deleted and no Coordinator exception is needed. The envelope method gains the store-empty check and the frame-turn precondition on the contact tick; the scene builder loses its no-floor path.
- Final (`own-build-5.log`: 0 warnings, 0 errors; `own-test-5.log`): the three envelope rows, the three ledger rows and the six slop-band rows (the restored mirror row included), 12 passed, 0 failed, 0 skipped.
- On the advisor's pre-commit audit: the envelope method regains the contact-work occurrence precondition; the two s_slop resting notes (`WeightTests`, `WorkshopPhysicsLawCylinderTests`) gain the defect's predicted value (δ_rest 1.95 mm); records reworded to the observed control readings. `own-build-6.log`: 0 warnings, 0 errors; `own-test-6.log` (the AReorienting rows, `WeightTests`, `WorkshopPhysicsLawCylinderTests`): 267 passed, 0 failed, 0 skipped.

## E9 — merge at the publication token and the full local round (20 December 2026)

- Candidate amended to `f16b9d6c` (hook: 151 passed, 0 skipped; `commit-3.log`). `git merge --no-commit origin/main` (`ff7ccb63`): one conflict, `sprint-status.yaml`, both sides kept (D's in-review line naming the merge; main's done line for `docs-planning-graph-consistency`); `SourceStoreInstanceTests.cs` and `WorkshopPhysicsLawTests.cs` merged without overlap. Before the merge commit, the merged tree's test build (`merge-build.log`, 0 warnings, 0 errors) and the 21 affected classes (`merge-affected.log`: the 20 of E8 plus `SourceStoreInstanceTests`): 1,197 passed, 0 failed, 0 skipped, so every tightened bound holds on the settled engine. Merge commit `9d2fd5ad` (hook: 151 passed, 0 skipped; `commit-merge.log`).
- Full round 1 on `9d2fd5ad` (`merged/`, `env.log` HEAD = `9d2fd5ad` before and after; `build-warnings.log`: the five compiler-log builds each 0 Warning(s), 0 Error(s)): WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374 passed; `CuriousContraptions.tests` 8,159 passed, 1 failed, 0 skipped. The failure: `HalfPrecisionGuardTests` matched the new tuple element name `Half` in `ReorientingBox`'s return type (`WorkshopPhysicsLawTests.cs:1661`), the guard's name scan; no gameplay effect. Renamed `Extents` (`own-build-7.log` 0 warnings, 0 errors; `own-test-7.log`: the guard and the AReorienting rows, 37 passed). Maintainability gate PASS (0 violations); `git diff --check origin/main` clean.
- Fix commit `b2348533` (hook: 151 passed, 0 skipped; `commit-fix.log`). Full round 2 on `b2348533` (`merged-2/`, `env.log` HEAD = `b2348533` before and after, tree clean; `build-warnings.log`: playtest, solution, web, CheckStagedTests and VerifyPolicy builds each 0 Warning(s), 0 Error(s)): WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, `CuriousContraptions.tests` 8,160 passed; 0 failed, `Skipped: 0` in every project; test exit 0. Maintainability gate PASS (0 violations, `maintainability.log`); `git diff --check origin/main` clean (`diff-check.log`, empty).
- Counts: `CuriousContraptions.tests` 8,160, all projects 9,014, on the merge with main `ff7ccb63`, whose own counts are 8,177 / 9,031: −17 / −17, that is D's −19 at `9ea6484d` plus the 2 rows this batch restores (the slop-band mirror row and the sprung reverse row; the Fan reverse row was edited in place, not added).
- This entry and the contract's Verification are recorded after the round in a records-only commit (run log and contract only, no build input), so the round's SHA `b2348533` is the tested tree.

## E10 — recheck items N1, N2, R1–R3 (20 December 2026)

Both rechecks of `dc69dd23` pass the code; five small items, one new commit on `dc69dd23`.
- N1 (`WorkshopPhysicsLawPrismaticTests` anisotropic L, note only): the named defects predicted on the locked pair (combined moments 1.5 × (1, 1.5, 2) kg·m², start frame 0.4 rad about z, common spin 0.337 rad/s, |L₀| = 0.850 kg·m²/s), integrating over the observed 1 s: stale frame (start-frame inertia kept, ω fixed in the world) → drift up to 0.066 kg·m²/s; isotropic inertia (each body's mean moment) → up to 0.245 kg·m²/s; correct 0; the 2 % bound, 0.017, is inside half the smaller gap (0.033), so it stays.
- N2 (`WorkshopPhysicsLawTests`): the paid rows' note gives the stale-frame release defect's predicted gain error (up to |L|·θ·(1/I_min − 1/I_max)·|r × λ| ≈ 1.5 J per N·m·s, of order 1 J, against the 3.0e-4 J allowance). The box had been declared before the floor for no reason, so the original order (floor, then box) is restored. Probe with the restored order (a temporary `Assert.Fail` printing the envelope reading, removed before the commit; `probe-test.log`): sustained excess 5.2e-6 J at tick 6 (yaw 0), 9.7e-7 J at tick 25 (yaw 90), none (−9.6e-6 J, yaw 37); transient at most 4.4e-5 m. The closest row, yaw 0, uses about half the 1e-5 J bound; the margin is stated in the test. The paid rows passed in the same run.
- R1–R3 (records): the contract's Count row, D5 and the D5 table row are restated against main at the merge (8,177 / 9,031 → 8,160 / 9,014, −17 / −17); E9's arithmetic is corrected (−19 + 2 restored rows; the Fan row was edited in place); `sprint-status.yaml` now says D publishes after `docs-planning-graph-consistency`.
- Prediction for the affected classes and the full round on the new commit: unchanged results (note-only changes plus the restored declaration order already observed passing in the probe run).

## E11 — full round on `5d8871c6` and publication (20 December 2026)

- Affected classes before the commit (`own-build-8.log` 0 warnings, 0 errors; `own-test-8.log`: `WorkshopPhysicsLawTests`, `WorkshopPhysicsLawPrismaticTests`, `HalfPrecisionGuardTests`): 192 passed, 0 failed, 0 skipped. Commit `5d8871c6` (hook: 151 passed, 0 skipped; `commit-recheck.log`). Prediction held.
- Full round 3 on `5d8871c6` (`merged-3/`; `env.log` HEAD `5d8871c6` before and after, `git status --short: []`; `build-warnings.log`: five compiler-log builds 0 Warning(s), 0 Error(s)): 17 / 131 / 332 / 374 / 8,160 = 9,014 passed; 0 failed, `Skipped: 0`; maintainability PASS; `git diff --check origin/main` clean.
- SnapshotApproval Pass on `5d8871c6`. `git ls-remote origin refs/heads/main` before: `ff7ccb63610019d7920d008f346b00ef2566c5c6`; ancestor check true; pushed `5d8871c65a9953603f5fc14be4cc93775cb06ac4:refs/heads/main` (`ff7ccb63..5d8871c6`); ls-remote after: `5d8871c65a9953603f5fc14be4cc93775cb06ac4`. Remote build, Pages and deployment unverified (29 October rule); browser qualification pending. Receipt in the contract.

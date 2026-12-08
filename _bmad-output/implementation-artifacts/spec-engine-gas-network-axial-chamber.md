---
title: 'ENGINE-GAS-NETWORK slice: the Chamber & Nozzle row of docs/design §4 (piston chamber, converging nozzle, ambient refill port, coordinate-coupled airflow input)'
type: 'feature'
created: '2026-11-30'
status: 'draft'
baseline_revision: 'not captured: planning only, re-derived at 0c95d0a5394c3f73d3658c39ac849b50f56b06d8; captured at dispatch from the published main that contains P1''s stories and the store-record slice (Code Map, Prerequisites)'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/design/constraints-drives-and-transmissions.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/sensors-controllers-and-events.md'
  - '{project-root}/docs/design/element-packages-and-bundles.md'
  - '{project-root}/docs/planning/elements/EL-039-air-reservoir.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: []
deferred:
  - { id: O-1, summary: 'Which single reaction a jet applies to its carrier (nozzle thrust or the Receiver row paired reaction)', evidence: 'review P2-BH2, P3-FO2, P4-FO1; run log E9, E11, E12', severity: medium }
  - { id: O-2, summary: 'G1 work-return tolerance beyond the P4 table', evidence: 'review P2-VG17; run log E9', severity: low }
  - { id: O-4, summary: 'D6 gives a piston store two readings of V', evidence: 'review K8, P3-FO3; run log E10, E11', severity: medium }
  - { id: P4-VG1, summary: 'Piston-work read meaning differs between G1 (U - U0) and B13 (gauge work)', evidence: 'review pass 4 verification gap item 1; run log E12', severity: high }
  - { id: P4-VG2, summary: 'G1 stability bound 0.05 J is below f32 resolution at U ~ 2e5 J', evidence: 'review pass 4 verification gap item 2; run log E12', severity: high }
  - { id: P4-VG3, summary: 'G2 thrust test has no positive floor; compressing load not isolated from the carrier', evidence: 'review pass 4 verification gap item 3; run log E12', severity: high }
  - { id: P4-VG4, summary: 'The committed coordinate-speed read has no test', evidence: 'review pass 4 verification gap item 4; run log E12', severity: high }
  - { id: P4-VG5, summary: 'G3 swept-volume oracle exact only near ambient', evidence: 'review pass 4 verification gap, non-blocking; run log E12', severity: low }
  - { id: P4-VG6, summary: 'G8 2 % of absolute pressure has no gameplay reason', evidence: 'review pass 4 verification gap, non-blocking; run log E12', severity: low }
---

<intent-contract>

## Intent

**Problem:** The engine has one gas store kind, an isobaric envelope that loses mass with no thrust and refuses refill (`CuriousContraptions.Abstractions/IsobaricGas.cs`, `GasRuntimeTests.FiniteOutflowChangesOneMassAndShapeWithoutThrustOrChangingDrySpinInertia`), and its airflow coordinate input takes a revolute coordinate only (`AirflowValues.cs:54-55`). The design's Chamber & Nozzle row ([multi-domain simulation §4](../../docs/design/multi-domain-simulation.md#sealed-gas)) needs a store whose volume is piston-coupled to a coordinate with adiabatic piston effort and a converging nozzle that emits mass, enthalpy and thrust; its Bellows jet flows at u = −sliderSpeed × 15. CAT-010 Bellows consumes it.

**Approach:** One bounded slice of `ENGINE-GAS-NETWORK` that follows §4, with recorded decisions where the design is silent (D2, D3, D6, D8, D9) and one recorded extension beyond it (D4: paying a jet through a prismatic coordinate, where §4 lists a revolute coupled input only), on unfamiliar test packages, with no element identity selecting a law. `docs/design/` on the published main that contains the documentation slice `docs-autonomy-closure` is the controlling source (owner, 30 November 2026, then pinned at `0c95d0a5`; repinned by coordinator ruling, 8 December 2026, so D4 follows Multi-Domain §4's shaft-paid allowance).

## Boundaries & Constraints

**Always:**
- The SealedGas row of multi-domain §4: store state m, V, U with R and C_v; P = P_amb + P_gauge; adiabatic ΔU = U₁((V₁/V₂)^{R/C_v} − 1); `Standard` or explicit `Vacuum` boundary; canonical empty state m = V = U = 0. f32 throughout; T, ρ and p derived, never written (EL-039 P1).
- The Chamber & Nozzle row: piston-coupled volume V(x) on a declared prismatic coordinate with adiabatic piston effort; a converging nozzle with declared throat area and typed regime `NoFlow`/`Subsonic`/`Choked` that emits mass, enthalpy and thrust.
- Refill uses the SealedGas row's port law, q = conductance·max(P_source − P_sink, 0), with momentum and enthalpy advection.
- The Airflow Source row's allowance min(F, P/u, E/(u·Δt)) and the Receiver row's allocation are reused unchanged, including `RotaryAirflowLawTests.LowFlowSelectsFirstZeroRatherThanFarSideOfPlateau`.
- For a chamber-fed jet, receivers are funded by exactly one path, the coupled coordinate (D4).
- Every jet applies exactly one reaction to its carrier. O-1's answer is one carrier-reaction rule for every airflow source and nozzle, never selected by chamber feed, attached source or receiver count.
- The gas step runs once per 1/480 s substep as the first L2S load of the [tick order](../../docs/design/physics-core-and-soa.md#solver-model) (EL-039 F5); no step repeats or restores state. Joules settle per commit (multi-domain §1).
- Typed atomic refusal at bundle, edit, compile, install and save-load boundaries.

**Never:**
- A law, input kind, event kind or field that `docs/design` does not state, unless a decision below records it as design-silent or, for D4 only, as an extension decided from game intent.
- An element-named branch or constant in engine code: a package's numbers (for Bellows the gain 15 and 4 N·s/m) are its declared data.
- A second coordinate field or kind beside the one coordinate reference (D4), or a second connectedness rule.
- Lines, hoses, commanded valves, cracking reliefs, compressors, expanders, mixtures, thermal coupling, fluid connection ports, the unloaded ambient reaction of an airflow source (`ENGINE-REACTION-THRUST`), the store record itself (P2) and the flow-speed binding (`ENGINE-PARAMETER-BOUND-FRAMES`).
- Fallback, compatibility branch, alias, migration, version branch or defaulted field.

## I/O & Edge-Case Matrix

| ID | Given / when | Then | Control and boundary |
|---|---|---|---|
| G1 | A sealed chamber (no nozzle, no port) on an unfamiliar prismatic joint is compressed and released by an external load | Adiabatic piston effort resists compression and returns the work on release (SealedGas row law; EL-039 P3, P4 table); the committed piston-work read equals U − U₀; mass unchanged; equal opposed chambers on one coordinate hold the body still (P10) | Carrier translation and rotation with no relative travel: zero piston work; travel limits keep V(x) > 0; a chamber in `Vacuum` reads the canonical empty state and exerts zero effort; a large chamber on a light plate rests stably (D8) |
| G2 | A chamber with a nozzle is compressed | Mass, enthalpy and thrust leave through the nozzle in the regime the throat law selects, with no receiver anywhere; one substep never moves more than the mass that brings P to P_amb | Equal pressure, empty store or zero swept volume: exact zero outward mass; the nozzle never passes inward flow; law-level regime boundaries at the critical ratio (EL-039 P6, P20 oracle) |
| G3 | The load is removed and the chamber expands below ambient | The refill port admits ambient gas by q = conductance·(P_amb − P) while P < P_amb, with enthalpy c_p·T_amb per kilogram, never past P_amb in one substep | Exact zero nozzle mass and exact zero port outward mass during expansion; `Vacuum` admits nothing; zero conductance admits nothing; an obstructed plate admits ρ_amb·ΔV_swept |
| G4 | An airflow source whose coordinate input names the chamber's prismatic coordinate; an external load drives one stroke | The allowance is nonzero only when u > 0 and the coordinate moves in its declared sense in that substep; receivers share it through the existing law; the committed payment read equals the work the coordinate pays | No receiver, one, several; occluded and missed receivers get exactly zero; coordinate at rest or moving against the sense, or u = 0: zero allowance; a held receiver's granted impulse per substep ≤ F·Δt; a Windmill below cut-in captures nothing |
| G5 | (a) The source sits off the chamber body's centre on a driven dynamic base; (b) the base translates and turns with the coordinate held fixed | (a) The carrier receives exactly one jet reaction (open item O-1), not a sum. (b) Piston work of magnitude ≤ 0.01 J, exactly zero nozzle mass and exactly zero airflow allowance. Row (b) carries CAT-010 B6's moving-carrier control (owner answer O2) | The base is moved by a supplied drive on a joint to a static frame, never by contact or rolling; base displaced by more than the chamber's full travel; the same motion with relative travel emits |
| G6 | Malformed declaration or edit: non-finite or non-positive throat area or V(x) at a limit; negative or non-finite conductance; a coordinate reference that does not resolve to a revolute or prismatic joint; foreign or duplicate store, nozzle or port reference; undefined regime enum; two volume writers on one store | Typed refusal, nothing installed | Admitted: zero conductance, the smallest positive throat area, a coordinate input with no declared port (connected by the one rule, D4) |
| G7 | Run, Pause, Step, Resume, Reset; Save then fresh Load; instances reordered | Authored ambient charge, zero reads and authored poses restored; decoded saved fields equal authored inputs; outcomes repeat on a second Run | Non-first and reordered stores keep typed identities; a stale generation is refused |
| G8 | One chamber discharge at 60, 120 and 240 Hz cadences | At one fixed game time while the gauge is still above 20 kPa, the same pressure and cumulative nozzle discharged mass | Pressure within 2000 Pa or 2 %, whichever is larger; discharged mass within 2 % of the 240 Hz run |

</intent-contract>

## Code Map

**Ownership and checkout.** Planning owner: the Claude Code planning session of 30 November 2026 (coordinator's dispatch; run log E1). Checkout `.claude/worktrees/bellows-12-4` at `0c95d0a5394c3f73d3658c39ac849b50f56b06d8`, clean at entry. No implementation owner is dispatched; implementation baseline is captured at dispatch. Policy is this checkout's published revision.

**Controlling source.** `docs/design/` as the Approach pins it, chiefly multi-domain §4 (Airflow Source, Airflow Receiver, SealedGas, Chamber & Nozzle rows), constraints §2, physics core §4, sensors §2–§3 and element-packages §2 (owner, 30 November 2026). Each decision cites its row and says whether it is design-stated, design-silent or (D4) an extension.

**Slice identity.** Sprint key `engine-gas-network`, one bounded slice of Story ENGINE-GAS-NETWORK: the design's Chamber & Nozzle row with its refill port and coordinate-coupled airflow input (owner answer C2: one slice). Renamed from the retired `spec-engine-axial-gas-nozzle.md` (owner answer C1; run log E7). Engine tier.

**Planned owned scope** (revalidated at dispatch; each actual new consumer is added here before editing):
- `CuriousContraptions.Abstractions/GasStoreDescriptor.cs`, `GasCouplingValues.cs`, `PhysicsGasRead.cs`, `AirflowValues.cs` (one coordinate reference), new `GasChamberValues.cs` and `ConvergingNozzle.cs`.
- `CuriousContraptions.Bundle/GasStoreDomain.cs`, `GasCouplingDomain.cs`, `AirflowDomain.cs`, `BundleSchema.cs`, `BundleValidator.cs`.
- `engine/gpu/WorkshopPhysicsCompiler.Gas.cs`, `WorkshopPhysicsCompiler.GasPlacement.cs`, `WorkshopPhysicsCompiler.Airflow.cs`, `GasSceneValidation.cs`, `GasReadValidation.cs`, `AirflowSceneValidation.cs`, `PhysicsGpuAbi.Gas.cs`, `PhysicsGpuAbi.GasWriters.cs`, `PhysicsGpuAbi.Airflow.cs`, `WorkshopWireFlatBuffers.Gas.cs`, `WorkshopWireFlatBuffers.GasRead.cs`, `WorkshopWireFlatBuffers.Airflow.cs`.
- `schemas/workshop_wire.fbs` and its build-generated C# and TypeScript accessors.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Gas.cs`, `WorkshopPhysicsEngine.ContinuousPrepare.cs`, `WorkshopPhysicsEngine.ContinuousSolve.cs` (coordinate load on any joint kind), `WorkshopPhysicsEngine.cs` (prismatic read), `PrismaticConstraintSolver.cs`, `ConstraintTrialState.cs`; new partial `WorkshopPhysicsEngine.GasChamber.cs`; `CuriousContraptions.Core/RuntimeSources.props`.
- Updated consumers of the coordinate reference: `elements/Fan/FanElementDeclaration.cs` and `CuriousContraptions.tests/FanIntegrationTests.cs`, `FanAdmissionTests.cs`, `AirflowRuntimeTests.cs`, `WireConformanceTests.cs`.
- Tests: new `CuriousContraptions.tests/GasChamberLawTests.cs`, `GasChamberRuntimeTests.cs`, `GasChamberAdmissionTests.cs`, `CoupledAirflowRuntimeTests.cs`; affected fixtures in `GasCapabilityTests.cs`, `GasRuntimeTests.cs`, `LawScene.Airflow.cs`.
- This contract and its run log. No `docs/design`, epics or other element spec is edited by this slice or by its planning change.

### Capability probe

Read-only probe by the planning owner at `0c95d0a5`, recomputed against `docs/design` (run log E2, E9, E11).

| Capability | Mark | Evidence or owner |
|---|---|---|
| Prismatic joint with stops, spring and one damping coefficient carrying a chamber load | present, untested | `BundleValidator.Slider` (`CuriousContraptions.Bundle/BundleValidator.cs:802`), prismatic rows `WorkshopPhysicsCompiler.cs:229-232`, spring and damper `WorkshopPhysicsEngine.cs:619-622`; damping `WorkshopPhysicsLawPrismaticTests.DeclaredDampingRemovesEnergyComparedWithTheSameStopFreeSpring` (`:71`). G1 adds the chamber-loaded test |
| Joint on a dynamic base | present, untested | sliders join the base body whatever its motion kind (`BundleValidator.cs:647`); free-base drive test `RevoluteDriveTests.cs:503`. G5 adds the test |
| Finite ideal-gas material, adiabatic accounting | present | `GasCapabilityTests.FiniteIsobaricDischargeAccountsEnthalpyPressureWorkAndCarriedMomentum` (`:38`), `PreparedSealedInventoryConservesMassAndAdiabaticEnergy` (`:13`) |
| Store record (m, V, U) with a piston-coupled volume | narrower | `GasStoreDeclaration` is isobaric-envelope-only and sphere-coupled (`GasCouplingValues.cs:22`); several stores per body already admitted (`GasSceneValidation.cs:39-41`). Owner: store-record slice (P2) |
| Piston chamber with adiabatic effort | missing | this slice (G1) |
| Converging nozzle emission | missing | this slice (G2); no throat law in production (run log E2) |
| Port law refill from the ambient boundary | missing | the conductance outlet exists only as envelope loss (`IsobaricGas.Discharge`, `IsobaricGas.cs:56`); this slice (G3) |
| Airflow coordinate input on a prismatic coordinate | narrower | `ContinuousWorkInput.Coordinate` is a `RevoluteConstraintId` (`AirflowValues.cs:54-55`); admission refuses other kinds (`AirflowDomain.cs:153`); connected only when a Mechanical link targets its port (`WorkshopPhysicsCompiler.Airflow.cs:74-77`, `ContinuousPrepare.cs:58`). This slice (G4, D4) |
| Committed coordinate-speed read on a prismatic coordinate | missing | no symbol (`rg -i "CoordinateSpeed\|SliderSpeed\|PrismaticSpeed"` empty). This slice (D10); consumed by `ENGINE-PARAMETER-BOUND-FRAMES`' binding |
| Flow speed bound to a committed coordinate speed | excluded; owner `ENGINE-PARAMETER-BOUND-FRAMES` | a declared value today (`AirflowValues.cs:46`); its committed-state binding (its consumer is Bellows) |
| Cone sampling, occlusion, shared receivers, paired reaction | present | `ConicalAirflowTests.ConeHasOpenAxialAndRadialBoundaries` (`:9`); `AirflowRuntimeTests.MovingSolidOcclusionIsResampledBeforeTransfer`, `MovingNozzleReceivesPairedForceAndMoment` (`AirflowGeneralityTests.cs:13`, `:189`) |
| Rotary capture | present | `WindmillIntegrationTests.PaidShaftTransportsRemoteCargoAndReverseStagesControlDirection` (`:79`) |
| Atmosphere boundary | present | `AtmosphereBoundary.For` (`AtmosphereBoundary.cs:10`); `FanIntegrationTests.ActualHubDoesNotOccludeThePaidConeButOffAndVacuumDoNotTransfer` (`:514`) |

**Applicable rules.** E1, E2, E3, E4, E5, E7, E8, E9 and D1–D7 apply (D7 as committed reads only). E6 does not apply: no scene asset.

### Decisions

Each cites `docs/design` at `0c95d0a5`; derivations in run log E3 ("Chamber stiffness" only), E9 and E11.

- **D1 Chamber (design-stated).** A sealed store whose volume is piston-coupled to a declared prismatic coordinate, V(x) = V_ref + A·(x − x_ref), admitted only with V > 0 across the travel; its gauge pressure acts on the coordinate as adiabatic piston effort, ΔU = U₁((V₁/V₂)^{R/C_v} − 1). *Source:* §4 Chamber & Nozzle row and SealedGas row; geometry from EL-039 P18.
- **D2 Nozzle (design-stated; direction and cap design-silent).** A converging nozzle with declared throat area and typed regime `NoFlow`/`Subsonic`/`Choked` emits mass, enthalpy and thrust whether or not any receiver exists; the carrier reaction is O-1's. Forward flow only, and one substep moves at most the mass that brings P to P_amb. *Source:* Chamber & Nozzle row; EL-039 P6, P7 and F5. Game intent: a nozzle never draws air in and never overshoots ambient.
- **D3 Refill port (design-stated law; one-way source design-silent).** An internal port with ambient as source and the store as sink, q = conductance·max(P_amb − P, 0), importing c_p·T_amb per kilogram of still ambient air and capped per substep at the mass that brings P to P_amb; `Vacuum` supplies nothing. It is not a connection port. *Source:* SealedGas row. Game intent: refill must not vent the compression.
- **D4 Coupled airflow input (extension decided from game intent).** §4's Airflow Source row lists a self-contained store, electrical demand or an "ideal nonreversing coupled `Revolute` shaft coordinate"; none can pay a plate's jet without free energy, so the coupled input is extended to any revolute or prismatic coordinate. One coordinate reference (joint kind plus identity) replaces `ContinuousWorkInput.Coordinate : RevoluteConstraintId`, with no parallel field. One connectedness rule for every coordinate input: it is connected when every port it declares is linked (vacuously when it declares none, as the Bellows does). The extension is of the coordinate kind only: a prismatic coupled input pays exactly as §4 states for the revolute shaft, through the resisting L4 row on its coordinate, and the jet's allowance in a substep is the energy that row absorbed in the previous substep, read from L8's committed ledger, carried for that one substep and 0 in a Run's first substep ([Multi-Domain §4](../../docs/design/multi-domain-simulation.md#4-conserved-fluid-gas-airflow--granular-subsystem)); the allowance is nonzero only when u > 0 and the coordinate moved in the declared sense in that previous substep. Owner: `ENGINE-GAS-NETWORK`, because the Chamber & Nozzle row is its only consumer and the row owner `ENGINE-REACTION-THRUST`'s scope does not add input kinds (engine stories index, order 33). Planning-gate item (P3).
- **D5 Flow speed (design-stated value as package data).** A source's flow speed u stays the declared value of the Airflow Source row; the Chamber & Nozzle row's "Bellows u = −sliderSpeed × 15" is that package's committed-state binding (gain 15, clamped at 0), delivered by `ENGINE-PARAMETER-BOUND-FRAMES` from the D10 speed read. u = 0 gives zero allowance. *Source:* Chamber & Nozzle row; element-free design D3.
- **D6 Empty state (design-stated rule; piston reading design-silent).** The canonical empty state m = V = U = 0 applies to the store's inventory read; a piston chamber's geometric volume V(x) is the committed coordinate geometry. This gives V two readings for a piston store (open item O-4). *Source:* SealedGas row.
- **D7 Damping (design-stated).** A slider declares one damping coefficient c; no per-direction damping. Bellows declares 4 N·s/m. *Source:* constraints §2 row 5; Chamber & Nozzle row ("4 N·s/m refill damping").
- **D8 Solve.** The pressure force (p − p_amb)·A is an L2S load on the piston coordinate, and the gas stiffness is one `Declared(γ·p·A²/max(V, V_min), 0, 0)` row on it about the current state (an L2S `RowSource`, in Push and Relax like the spring row, not emitted when p = 0); admission refuses a declared V_min ≤ 0 and a stroke reaching V ≤ V_min; prismatic row 5 is unchanged; the committed travel updates U by the adiabatic relation. *Source:* the `Chamber` row of [multi-domain §4](../../docs/design/multi-domain-simulation.md#4-conserved-fluid-gas-airflow--granular-subsystem); an explicit stiffness-free force is unstable at the Bellows scale (ω·h up to 2.1, run log E3 "Chamber stiffness").
- **D9 Material and constants (design-silent values).** Air R 287, C_v 718 J/(kg·K), ambient 101 325 Pa (`Standard`) or 0 Pa (`Vacuum`), 288 K, limits per EL-039 P14. *Source:* SealedGas row boundaries; EL-039 F1, F2, P14.
- **D10 Reads (design-stated settlement).** Committed reads: store m, V, U and pressure; cumulative piston work; nozzle mass, enthalpy and momentum out; port mass and enthalpy in; the payment each coupled source draws from its coordinate; and the coordinate's committed speed. All settle as exact accepted per-commit joules. *Source:* multi-domain §1; they serve CAT-010 B13 and D5.
- **D11 Deleted (design-stated).** The store's refill refusal (`IsobaricGas.cs:81`) goes with the store record (P2), because the port law lets a store gain mass through a port. *Source:* SealedGas row; epics *Deletes*.

### Open items for the planning gate (P3)

- **O-1** (P2-BH2) Which single reaction a jet applies to its carrier: the nozzle's thrust, or the Receiver row's paired reaction. Owner: root coordinator at P3.
- **O-2** (P2-VG17) The G1 work-return tolerance beyond the P4 table. Owner: P3.
- **O-3** D4 itself, an extension of the Airflow Source row's input list. Owner: P3, with the owner's acceptance.
- **O-4** (K8) D6's two readings of V for a piston store. Owner: P3.
- **O-5** (P2-IA7) The store-record slice (P2) has no contract; tracked as sprint key `engine-gas-network-store-record`. Owner: root coordinator.

Carried planned-test items (review pass 4, verification gap), each with the reviewer's smallest fix, settled at P3:
- **P4-VG1** G1 and B13 give the piston-work read two meanings. Fix: define the D10 read as gauge work ∫(P − P_amb)·(−dV), positive under compression; G1 asserts read = (U − U₀) + P_amb·(V − V₀) with a tolerance relative to that work.
- **P4-VG2** G1's 0.05 J stability bound is about 3 f32 steps of U at the Bellows scale. Fix: build the energy from the plate terms plus the cumulative gauge-work read, or scale the bound to the plate's energy (for example 0.5 J).
- **P4-VG3** G2's thrust test has no positive floor and does not isolate the compressing load. Fix: require momentum out ≥ ∫ṁ·v_throat from the P20 law at the committed pressures (or a stated floor), and compress with a drive between plate and carrier.
- **P4-VG4** The coordinate-speed read has no test. Fix: in G4, assert the read equals Δ(committed travel)/Δt with its sign within a gameplay tolerance, zero at rest, on a prismatic and a revolute coordinate.
- **P4-VG5** (non-blocking) G3's ρ_amb·ΔV_swept oracle is exact only near ambient. Fix: use a high-conductance fixture.
- **P4-VG6** (non-blocking) G8's 2 % of absolute pressure is about 12 % of a 20 kPa gauge reading. Fix: record a gameplay reason or use a gauge-relative bound.

### Eight design answers

1. **Behaviour:** G1–G8: piston work, unloaded nozzle emission, silent port refill, coordinate-paid jet with receivers, carrier independence, refusal, lifecycle, cadence.
2. **Reusable:** the design's piston chamber, converging nozzle and port law on the store record; one coordinate reference and connectedness rule for coupled airflow inputs; a coordinate-speed read.
3. **Declared:** package data names the joint, store, V_ref, A, throat area, port conductance, the source's cone, force and sense; no product constant in the engine.
4. **Execution:** declaration → admission → compiled chamber, nozzle, port and source rows → gas step → solve (piston row, coupled coordinate load) → airflow pass → commit of store state and reads.
5. **Ownership:** the simulation is the only writer of gas state, reads and impulses; Reset restores the authored ambient charge; saves hold authored inputs; a refusal changes nothing.
6. **Generality:** unfamiliar test packages, opposed chambers, a driven dynamic base, reordered instances, three cadences; the Fan's revolute input moves to the same reference.
7. **Deleted:** the `RevoluteConstraintId` field of `ContinuousWorkInput.Coordinate` and the revolute-only coordinate load path (`ContinuousPrepare.cs:54-62`), replaced by the one reference (D4); the refill refusal (P2, D11). No compatibility path.
8. **Uncertain:** P1–P3 and open items O-1 to O-5.

### Owner answers (30 November 2026)

Relayed by the coordinator (run log E7, E9).
- **Controlling source:** `docs/design/` as the Approach pins it wins over CAT-010, the epics and other specs; the planning text conforms to it, and D4 is recorded as an extension.
- **C1** Renamed to `spec-engine-gas-network-axial-chamber.md` with its run log.
- **C2** One slice.
- **C3** (cracking pressure as a difference) does not arise here: the design's nozzle and port laws use no cracking pressure. It stays open against `epics.md:4807`, TH-17 and TH-35, owned by the root coordinator for the ENGINE-GAS-NETWORK valves planning (run log E11, K9).
- **O2 (Bellows)** CAT-010 B6's moving-carrier control is proven by G5(b).
- **O1, O4 (Bellows)** Bellows's prerequisites are the set in [CAT-010 §8](../../docs/planning/elements/CAT-010-bellows.md#8-delivery), each at its place in the [current programme](../../docs/planning/invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers); Bellows replans at its campaign first-use slot.

### Prerequisites and retry conditions

- **P1** Engine programme orders 1–10 (owner decision 3a), `ENGINE-STATE-DELTAS` (order 10a) and orders 17, 21 and 22 (`ENGINE-SIGNAL-NODES`, `ENGINE-RUN-LENGTH`, `ENGINE-CONNECTION-MATERIALS`): the gas story's *Depends on*, each at its place in the [current programme](../../docs/planning/invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers). Owner: root coordinator. Retry: each done in `sprint-status.yaml` on published main.
- **P2** The ENGINE-GAS-NETWORK store-record slice: one store state (m, V, U) per the SealedGas row with a typed volume source, the sphere-only coupling and the refill refusal deleted (D11), CAT-003 re-qualified. Owner: root coordinator. Retry: a contract exists, it is published, and the probe row is re-marked present.
- **P3** Independent planning Scoped Pass on D1–D11, the G-rows and open items O-1 to O-5. Owner: root coordinator.

## Tasks & Acceptance

**Execution (after P1–P3):**
- Abstractions, bundle, compiler and validation — chamber, nozzle, port, coordinate reference and speed read with exact references and refusals (G6); Fan declaration moved to the one reference.
- ABI, schema and wire — demand-sized rows; regenerated accessors.
- Simulation — piston soft row, capped nozzle and port flows in the gas step, coupled coordinate load, reads at commit.
- Tests G1–G8 on unfamiliar test packages; Fan tests updated.

**Acceptance Criteria:**
- Given unfamiliar chamber, nozzle, port and coupled-source declarations, when production ticking runs G1–G8, then each outcome and control holds through compiler, worker, committed reads, wire and save-load, with no engine code naming a package.
- Given an invalid declaration, when the runtime returns, then committed gas, impulses and events are unchanged.

## Spec Change Log

- 30 November 2026: re-derived at `0c95d0a5` (run log E1); E6 correction; owner answers and rename (E7); review pass 1 (E8).
- 30 November 2026: conformed to `docs/design` (E9); review pass 3 repairs (E11): D4 labelled an extension with one reference and one connectedness rule, open items O-1 to O-5, per-substep caps, coordinate-speed read, planned-test additions.

## Review Triage Log

- No independent planning audit has run on this revision; planning gate pending (P3). Review passes 1–3 are dispositioned in run log E9 and E11; open items O-1 to O-5 above.

## Verification

### Acceptance-to-test table

All tests are planned, not executed. Planned tests are provisional until the P3 planning gate, which settles O-1 to O-5 and P4-VG1 to P4-VG6.

| Row | Planned test | Control and boundary |
|---|---|---|
| G1 | `GasChamberLawTests.PistonEffortReturnsItsCompressionWork`; `GasChamberRuntimeTests.PistonWorkReadEqualsTheStoresEnergyChange`; `GasChamberRuntimeTests.OpposedEqualChambersHoldStill`; `GasChamberRuntimeTests.ALargeChamberRestsStablyOnALightPlate` | P4 table; piston-work read = U − U₀ within 0.1 % of U (an interface invariant); carrier motion without relative travel; `Vacuum` empty with zero effort; opposed chambers within 1 mm over 2 s; large chamber: max over 2 s of (plate KE + PE + spring energy + U − U_ref + P_amb·(V − V_ref)) minus its start ≤ 0.05 J |
| G2 | `GasChamberLawTests.NozzleRegimesFollowThePressureRatio`; `GasChamberRuntimeTests.CompressedChamberDischargesWithNoReceiver`; `GasChamberRuntimeTests.NozzleThrustPushesItsCarrierOpposite` | equal pressure, empty store, zero swept volume: exact zero; nozzle inward mass exactly zero; no substep crosses P_amb; P20 oracle; the carrier's impulse equals the single reaction O-1 selects, for every receiver count including none (`NozzleThrustPushesItsCarrierOpposite` is provisional until O-1 settles) |
| G3 | `GasChamberLawTests.PortFlowFollowsConductanceTimesPressureDifference`; `GasChamberRuntimeTests.ExpansionRefillsThroughThePortWithoutNozzleFlow` | literal conductance and ΔP give q; ΔP = 0 and zero conductance give 0; enthalpy in = m_in·c_p·T_amb within 0.5 %; port outward mass exactly zero; `Vacuum` zero; obstructed admission ρ_amb·ΔV_swept within 0.5 % |
| G4 | `CoupledAirflowRuntimeTests.APrismaticCoordinatePaysItsReceivers`; `CoupledAirflowRuntimeTests.ACoordinateAtRestOrReversedPaysNothing` | none, one, several receivers; occluded and missed exactly zero; coordinate energy loss minus the same stroke with no receiver ≥ payment read − 0.01 J; payment read ≥ receivers' computed work − 0.01 J; held receiver impulse per substep ≤ F·Δt; Windmill below cut-in |
| G5 | `CoupledAirflowRuntimeTests.OffsetSourceOnADrivenBaseAppliesOneReaction`; `GasChamberRuntimeTests.CarrierMotionWithoutRelativeTravelPumpsNothing` | (a) carrier impulse equals one reaction, not their sum; (b) base displaced more than the full travel with q held: exact zeros and piston work of magnitude ≤ 0.01 J |
| G6 | `GasChamberAdmissionTests.InvalidChamberNozzlePortOrInputNeverReplacesTheWorld` | refusals listed in G6; admitted bounds |
| G7 | `GasChamberRuntimeTests.ResetLoadAndRejectedTrialsRestoreAuthoredGas` | reference is the committed read after construction and before the first tick, fixture at rest; Pause/Step/Resume; reordered and non-first stores; stale generation |
| G8 | `GasChamberRuntimeTests.DischargeAgreesAcrossCadences` | 60, 120, 240 Hz at a fixed instant before venting ends |

**Tolerances.** Absolute pressure 2000 Pa or 2 %, whichever is larger; gas mass conservation 0.5 % (F6). G8's discharged mass within 2 %: a cadence difference below 2 % of a burst cannot change whether a receiver crosses its target. Receiver and load energies are computed by the test from committed poses and velocities; a receiver's positive floor is 0.01 J (a Tennis ball lifted 2 cm is 0.011 J) and "≤" comparisons allow 0.01 J. G1's 0.05 J stability allowance is a tenth of CAT-010 B13's 0.5 J; an unstable integration grows without bound. Intentional zero, typed IDs, enums and authored Reset are exact. Stall guard 20 s game time (F6). No hashes, trajectory goldens, skipped tests or mutants.

**Commands (implementation, not planning):** the maintainability gate (E9, both canaries), matching normal compiler builds, affected tests with `--no-build --no-restore`, then one full local round under `caffeinate -i` with `Skipped: 0`, then normal hooks ([local test authority](../../docs/delivery-workflow.md#local-test-authority)). Six-layer Auto review and exact-SHA SnapshotApproval precede publication.

## Auto Run Result

Status: draft. Planning conformed to `docs/design` with recorded decisions and the D4 extension; implementation not authorised. Next: the independent planning audit (P3), including open items O-1 to O-5, once P1 and P2 are published.

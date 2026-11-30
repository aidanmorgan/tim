# Run log: ENGINE-GAS-NETWORK slice, axial gas chamber, throat paths and gas-fed jet

Append-only. Contract: [spec-engine-gas-network-axial-chamber.md](../spec-engine-gas-network-axial-chamber.md). Entries E1–E6 were written under the earlier file name `run-logs/spec-engine-axial-gas-nozzle.md` and moved here unchanged on 30 November 2026 (E7); only this header's contract link was re-pointed.

## E1 — Entry and history (30 November 2026)

Owner request (30 November 2026, relayed by the coordinator): refresh the Bellows content from the updated design and work out delivery. Planning owner: Claude Code planning session dispatched by the coordinator, working only in `.claude/worktrees/bellows-12-4` at `0c95d0a5394c3f73d3658c39ac849b50f56b06d8` (`git rev-parse HEAD`; `git status --short` empty at entry). Planning only: no build, test round, mutant, browser run, commit, stage or push.

History, read-only reference evidence (not context, not policy, not a prerequisite):
- `/Users/aidan/orca/workspaces/tim/tim-12-4-bellows/_bmad-output/implementation-artifacts/spec-engine-axial-gas-nozzle.md` (Codex draft, 21 November 2026, baseline `4f193bb2`, status draft) and its run log `run-logs/spec-engine-axial-gas-nozzle.md` in the same workspace.
- Its independent planning audit returned Incomplete with two missing design answers: outlet physical control and work semantics, and the finite inlet law and sizing. The reviewer's own suggestions (a pressure-balanced zero-swept-volume aperture; reusing the nozzle law for intake) were not approved there.
- The draft cited `docs/finite-gas-foundation.md`, which commit `2ffc0d89` folded into `docs/design/`; `7d5a0262` then restored target-only wording in `docs/design/`. This revision cites `docs/design/multi-domain-simulation.md`, `docs/design/constraints-drives-and-transmissions.md` and the pneumatic conventions in EL-039 instead.
- The draft planned three further separately named slices (directional damping, prismatic stroke observation, prismatic travel presentation). Those names are retired: [engine stories index](../../../docs/planning/elements/readiness/engine-stories-index.md) section 3 maps `engine-axial-gas-nozzle` and ENGINE-PRISMATIC-STROKE-OBSERVATION to ENGINE-GAS-NETWORK and ENGINE-PRISMATIC-TRAVEL-PRESENTATION to ENGINE-CAPABILITY-INSTANCES (coordinator decision 29); reconciliation C6 makes ENGINE-GAS-NETWORK the nozzle and chamber owner.
- The legacy September Bellows (`parts/BellowsPart.cs`, `82992b84`) and the legacy gas files harvested at `a6c914e` are history only.

Authorities loaded at `0c95d0a5`: `AGENTS.md`; `_bmad/custom/bmad-loop-protocol.md` (Capability probe, Slice shapes, Review tiers, Slice record, Planning and repair transitions); `_bmad/custom/role-cards.md`; `_bmad/custom/element-free-engine-design.md`; `_bmad/custom/project-engineering-contract.md` (headings and E-families); `docs/testing-guidance.md` (float rules); `docs/planning/elements/CAT-010-bellows.md`; `docs/planning/invest/vertical-delivery.md` (programme, delivery order, "Conserved airflow and buoyancy" row); `TODO.md`; `docs/design/README.md`, `multi-domain-simulation.md`, `constraints-drives-and-transmissions.md` §1–2, `sensors-controllers-and-events.md` §1–3, `animation-and-rendering.md` §2, `architecture-and-isolation.md` §5; `docs/planning/elements/EL-039-air-reservoir.md` (F1–F11, P1–P20); epics Story ENGINE-GAS-NETWORK and Story 12.4; the engine stories index; completion-ledger rows ES-02 and FU-06; both spec templates.

## E2 — Capability probe commands (planning owner, read-only)

No scout child was launched; the planning owner ran the probe directly. Commands (from the checkout root):
- `rg -n "Damping" CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs engine/gpu/*.cs` → single slider damping read at `WorkshopPhysicsEngine.cs:619`, spring and damper built by `SoftConstraintCoefficients.FromSpring` at `:620-622`.
- `sed -n 1,60p CuriousContraptions.Abstractions/GasCouplingValues.cs` → `GasStoreDeclaration` (`:22`) is isobaric (`IsobaricGas.Prepare`), with boundary and gauge pressure and conductance; no volume law.
- `sed -n 25,110p CuriousContraptions.Abstractions/AirflowValues.cs` → `AirflowInputDescriptor` variants Store, Electrical, Coordinate; `ContinuousWorkInputKind` (`:19`) has no gas member.
- `sed -n 1,25p CuriousContraptions.Abstractions/PhysicsGasRead.cs` → `GasStoreRead.Validate` (`:11`) requires (m = 0) ⇔ (V = 0) ⇔ (U = 0).
- `rg -l -i "nozzle|choked|subsonic" --type cs` → no throat law in production; only airflow "nozzle" naming of cone sources and test names.
- Test existence (each `rg -n "public (async Task|void) <name>"`): `SliderInstanceTests.ThePlateHoldsItsLowerAndUpperStops` (`:61`), `ConicalAirflowTests.ConeHasOpenAxialAndRadialBoundaries` (`:9`), `AirflowRuntimeTests.MovingSolidOcclusionIsResampledBeforeTransfer` and `MovingNozzleReceivesPairedForceAndMoment` (`AirflowGeneralityTests.cs:13`, `:189`, partial class `AirflowRuntimeTests`), `WindmillIntegrationTests.PaidShaftTransportsRemoteCargoAndReverseStagesControlDirection` (`:79`), `RotaryAirflowLawTests.LowFlowSelectsFirstZeroRatherThanFarSideOfPlateau` (`:10`), `GasCapabilityTests.FiniteIsobaricDischargeAccountsEnthalpyPressureWorkAndCarriedMomentum` (`:38`), `GasRuntimeTests.FiniteOutflowChangesOneMassAndShapeWithoutThrustOrChangingDrySpinInertia` (`:150`), `FanIntegrationTests.ActualHubDoesNotOccludeThePaidConeButOffAndVacuumDoNotTransfer` (`:514`), `RevoluteDriveTests.ADriveOnAFreeBaseTurnsItTheOtherWayAndCountsWorkFromTheRelativeSpeed` (`:503`).
- `GasSceneValidation.cs:39-41` gathers every store on a body; `deferred-work.md:519` records that the epics *Present today* "one finite gas store per body" is stale. Carried forward: the store-record slice (prerequisite P2) states several stores per body as present.

## E3 — Design derivations for D1–D9

**Chamber stiffness (D6).** Linearised adiabatic stiffness k = γ·p·A²/V. For a 1.2 × 0.92 m footprint (A = 1.104 m²) and a 0.71 m rest gap, V = 0.784 m³ at rest and 0.342 m³ at 0.4 m compression. At ambient p: k = 1.4 × 101 325 × 1.219 / 0.784 = 220 kN/m at rest and 505 kN/m at full compression. On a 0.5 kg plate ω = √(k/m) = 664 and 1005 rad/s; with h = 1/480 s, ω·h = 1.38 and 2.09. Explicit symplectic Euler needs ω·h < 2, so an explicit force fails at full compression; a soft implicit row does not.

**Outlet as a forward-only throat path (D1).** With refill keeping a resting chamber at ambient, only volume decrease raises gauge pressure, so "opens only on inward motion" is an outcome. A declared cracking difference Δp_c gives exact zero for stop jitter and for side or underside contacts (which cannot move a plate held at its upper stop) and leaves a residual gauge under a held load, matching CAT-010 §5 "held compression is spring plus residual chamber pressure". No actuator, aperture or swept-volume state exists, so the planning audit's "zero reversal" concern reduces to: the path is closed whenever upstream minus downstream < Δp_c, and never carries reverse flow.

**Work chain (D2, D3).** The jet's kinetic energy per substep is ½·ṁ·u²·h ≤ discharged enthalpy (P7). The delivered airflow law pays work = granted impulse × u with granted impulse ≤ P·h/u, so with P = ½·ṁ·u² receivers can never take more than the jet's kinetic energy. A gas-fed source with F = thrust alone could pay up to ṁ·u²·h (twice the jet's kinetic energy) to a receiver moving near u; the P bound removes that free energy.

**Feasibility (not acceptance) for a 1.104 m² chamber, outlet A_t = 0.05 m², intake 0.2 m², air at 288 K, ρ = 1.226 kg/m³.**
- Bowling ball (4 kg) at about 4 m/s on the plate: transient throat speed ≈ 4 × 1.104 / 0.05 = 88 m/s, gauge ≈ ½ρu² ≈ 4.8 kPa (subsonic), plate force ≈ 5.3 kN, deceleration over about 3 ms and 7 mm; peak thrust ≈ ρ·A_t·u² ≈ 475 N, capped for receivers by MaximumForce (18 N default).
- Then the ball rides the plate down: net load ≈ 39.2 + 4.9 − (8 + 20c) ≈ 32 N at c = 0.2, gauge ≈ 29 Pa, u ≈ 6.9 m/s, ṁ ≈ 0.42 kg/s, thrust ≈ 2.9 N, jet power ≈ 10 W, plate speed ≈ 0.31 m/s, about 1.3 s of jet.
- Refill with no load: spring net ≈ 16 − 4.9 = 11 N at full compression, suction gauge ≈ −10 Pa, intake speed ≈ 4 m/s, about 0.8 m³/s, plate return ≈ 0.7 m/s before outward damping: under about 1 s.
These are plausibility checks for the Bellows replan. Final throat and intake areas are package data chosen there (D5).

**Cracking difference (C3).** A spring-loaded check or relief valve opens when (p_up − p_down)·A_valve exceeds its spring force, a pressure difference. An absolute set point would make a relief behave differently in Vacuum from the physical valve. The epics wording ("absolute pressure is at or above the declared cracking pressure") is the story text to align; the default is the difference.

## E4 — Planning gate status

No independent planning audit ran on this revision. Status stays draft. The 21 November verdicts are history only (E1). The next gate is a context-free planning audit (Informed auditors card) on D1–D9, G1–G8 and C1–C3, after P1 and P2 are published.

## E5 — File name (coordinator decision C1)

The coordinator asked for this contract at `spec-engine-axial-gas-nozzle.md`. `engine-axial-gas-nozzle` is a retired name (engine stories index section 3; reconciliation C6), and CAT-010 says the law is "carried by ENGINE-GAS-NETWORK, not by a separately named slice". The contract is written at the requested path, titled as an ENGINE-GAS-NETWORK slice, and the rename is put to the coordinator with default `spec-engine-gas-network-axial-chamber.md`. Completion-ledger FU-06 keeps its false-positive entry while the name stands.

## E6 — Self-review correction before hand-back (30 November 2026)

An advisor review of the draft found the ledger booked ambient boundary work inside the coordinate's work. Over a 0.44 m³ stroke that term is about p_amb·ΔV ≈ 45 kJ, so "chamber work ≤ strike + 0.5 J" (CAT-010 B13) could never hold, and "jet kinetic energy ≤ discharged enthalpy" does not bound work because enthalpy includes the ambient gas's c_p·T ≈ 290 kJ/kg. Corrected: the committed chamber-work read is gauge work ∫(p − p_amb)·(−dV); ambient boundary work is booked separately; D2 now states strike ≥ gauge work ≥ jet kinetic energy ≥ receiver work; G4 gains `GasJetRuntimeTests.AStrokeNeverPaysMoreThanItsGaugeWork` on a non-Bellows fixture. G2's Vacuum choke is restated as a law-level oracle, since a chamber starts empty in Vacuum (D7). The E3 "Work chain" paragraph above is superseded on the work bound by this entry.

Write validation: both contract creates and both run-log creates were validated by `anvil_validate_write` on a preview only before writing; the ω·h edit, the `CoordinateTravelValues.cs:16-24` edit and three of the four CAT-010 edits were applied before validation and validated afterwards; all corrections in this entry were validated first. Every result was `allow`.

### Close note (planning)

Draft re-derived; no runtime candidate. Unresolved: P1–P3 and C1–C3, all owned by the root coordinator except P2 (ENGINE-GAS-NETWORK planner). No measurements of blocked or test time exist for this planning task.

## E7 — Owner answers and rename (30 November 2026)

Handled coordinator message (30 November 2026): the owner accepted every recommended default. C1: rename to `spec-engine-gas-network-axial-chamber.md` and this run log; C2: one slice; C3: cracking pressure is a difference across the path, and the epics wording is aligned in this change; O1 and O4: prerequisites run in roadmap order after S6e–S6g and the engine programme, and Bellows replans at its campaign first-use slot; O2: CAT-010 B6's moving-carrier control is proven by G5's dynamic-base fixture and the Bellows contract cites it.

Actions, each validated by Anvil with full content (or the exact search/replace) before writing, every result `allow`:
- Created `spec-engine-gas-network-axial-chamber.md` (the previous contract with the owner answers in its Code Map, G5 carrying B6's carrier control, P3 reduced to the planning audit) and this run log (E1–E6 moved unchanged).
- Deleted the untracked `spec-engine-axial-gas-nozzle.md` and `run-logs/spec-engine-axial-gas-nozzle.md` after `operation=delete` validation.
- `_bmad-output/planning-artifacts/epics.md`, Story ENGINE-GAS-NETWORK *Valves and paths*: the cracking relief opens while its upstream side's absolute pressure exceeds its downstream side's by at least the declared cracking pressure, a difference across the path. A wording alignment to the owner's answer; no other story text changed.
- Re-pointed CAT-010 lines 7, 110 and 116, completion-ledger FU-06 and the Bellows contract and run log to the new name.
- Listed, not edited: `docs/planning/elements/TH-17-kettle.md` states its relief as 200 000 Pa absolute; under C3 it becomes a declared difference (98 675 Pa under Standard) at the Kettle's own planning. EL-019's liquid check valve already uses a cracking head difference, consistent with C3.

### Close note (planning, supersedes the close note above)

Draft; owner decisions C1–C3, O1, O2 and O4 answered. Unresolved: P1 and P2 unpublished; P3 independent planning audit not run. Owner: root coordinator (P2: the ENGINE-GAS-NETWORK planner). No runtime candidate; no measurements of blocked or test time.

## E8 — Review pass 1 repairs (30 November 2026)

Handled coordinator message (30 November 2026): review pass 1 on the planning-records candidate returned confirmed findings; the slice is now engine tier because it edits `docs/design/`. Every write below was validated by Anvil before writing (full content for the contract rewrite, exact diffs or search/replace for edits), every result `allow`.

Forward-Only:
- **FO1** CAT-010 line 29 (declaration) and line 75 (behaviour) now state the D1/D4 throat paths: a forward-only outlet open while gauge is at least its cracking difference, a one-way ambient intake, no reverse flow, silent refill. File still 180 lines.
- **FO2** `docs/design/multi-domain-simulation.md` §4: the Airflow Source row names the gas-fed input; the SealedGas row replaces the linear conductance path law with the one converging throat law, states one empty-state rule ((m = 0) ⇔ (U = 0), V from the declared volume law) and that a store gains mass only through a declared path; the Chamber & Nozzle row replaces the element-named plate-speed law with the element-free chamber, outlet and intake law. The contract's deferral is dropped; D10 records the resolved conflicts (closes planning-audit G2 and FO5).
- **FO3** TH-17 lines 42, 86, 148, 181 and TH-35 lines 40, 144 restate the reliefs as cracking differences (98 675 Pa and 48 675 Pa) that keep their absolute ceilings (200 000 Pa and 150 000 Pa) under Standard; TH-17 A5's and TH-35 A3's ceilings are unchanged. TH-17 line 42 was added because it declares the same relief.
- **FO4** D11 and P2 record the deletion of the `IsobaricGas.cs:81` refill refusal; the Always list states that a store gains mass only through a declared path.

Element-Free:
- **G1** D3 names `GasPathAirflowInput(Selection, LocalGasPathId Path)` (resolved kind `ContinuousWorkInputKind.GasPath`), the declared fields it carries (reach, terminal radius, maximum force) and refuses (nonzero `FlowSpeed`, `MaximumPower`, mixed inputs), and the execution path: the gas step writes u, F and P into the source row, and the existing payment trial `ContinuousPaymentsFit` (`ContinuousSolve.cs:118`) fits the allocation within E = the jet's substep kinetic energy as that input's balance, under the unchanged `ConicalAirflow.LimitSource` (`ConicalAirflow.cs:29`) cap. G6 gains the refusal cases.
- **G3** "Joint on a dynamic base" and the stops/spring/damping row are present, untested, citing `BundleValidator.Slider` (`:802`, called at `:647`) and the prismatic rows `WorkshopPhysicsCompiler.cs:229-232`; G1 and G5 add the tests; G5's base is moved by a supplied drive on a joint to a static frame, not contact or rolling.
- **G4** Applicability record and eight design answers added.
- **G5** D5 admits any finite throat area A > 0 (no ceiling; the equalisation clamp bounds every area) and C_d in (0, 1].
- **G7** G8 compares at a fixed game time while the gauge is still above 20 kPa.
- **R4** EL-037, EL-038, EL-040, EL-042 and EL-045 ownership lines realigned to this slice in target wording.

Verification Gap: (1) gauge tolerance 0.25·Δp_c with its reason, F6 only for absolute pressure and mass; (2) ledger closure kept as an interface invariant at 0.5 % of the dominant booked term, gameplay carried by the chain bounds; (3) G4 chain uses test-computed energies from committed poses and velocities with a 0.01 J positive floor; (8) G2 law-level case at Δp_c and the next f32 below; (9) G6 refusals and admitted bounds; (10) G5(b) holds q fixed while the base moves past the stroke threshold distance; (11) G7 names its decoded comparisons; (12) G4's control is now "no external load". G1's exhausted control names Vacuum and opposed chambers get 1 mm over 2 s; G5 is split into two tests. Items 4–7 belong to the Bellows contract (its run log E9).

Not closed: none of the relayed findings. The Bellows-specific numbers remain proposals for the R6 replan.

### Close note (planning, supersedes the close notes above)

Draft; review pass 1 repaired. Unresolved: P1 and P2 unpublished; P3 independent planning audit not run. Owner: root coordinator (P2: the ENGINE-GAS-NETWORK planner).

## E9 — Conformance to docs/design and finding dispositions (30 November 2026)

Handled coordinator messages (30 November 2026): (1) owner decision to narrow the candidate, restoring `docs/design/multi-domain-simulation.md`, TH-17, TH-35, EL-037, EL-038, EL-040, EL-042, EL-045 and `epics.md` exactly to `0c95d0a5`; (2) owner correction superseding the "owner deferral" framing: `docs/design/` at `0c95d0a5` is the design authority, and CAT-010, the epics, other specs and these contracts conform to it.

Restoration: the nine files were returned to `0c95d0a5` by validated reverse edits (each Anvil `allow`), not by rewriting whole files, because `epics.md` is too large to resend; `git diff 0c95d0a5 -- <path>` is empty for all nine. All later writes were Anvil-validated before writing, full content for the contract rewrite.

**Design reading (controlling text).** multi-domain §4: SealedGas row (m, V, U; P = P_amb + P_gauge; adiabatic ΔU; port law q = conductance·max(P_source − P_sink, 0); canonical empty state m = V = U = 0; `Standard`/`Vacuum`); Chamber & Nozzle row (piston-coupled V(x); throat area and regime; adiabatic piston effort; nozzle emits mass, enthalpy and thrust; "Bellows u = −sliderSpeed × 15, 4 N·s/m refill damping"); Airflow Source row (allowance min(F, P/u, E/(uΔt)); inputs: self-contained store, electrical demand, ideal nonreversing coupled revolute shaft coordinate); Receiver row. constraints §2 row 5: one damping c and an independent rest position. sensors §2: Threshold Node over coordinate travel with re-arm levels and crossing pulses; §1 and §3: `CoordinateTravelReached` is one-shot. ENGINE-PARAMETER-BOUND-FRAMES (epics): committed-state binding of a declared value.

**Decisions with citations** are D1–D11 in the contract. Deleted as not stated by the design: the gas-fed `GasPathAirflowInput`, the gauge/ambient ledger split, the cracking difference, one throat law for every path, directional damping, a new stroke event kind.

**Finding dispositions (authoritative carry-forward list).** "Superseded" means superseded by conformance to `docs/design`; "applied" means the finding still applied and the conformed text now meets it; "carried" names where it waits.

Review pass 1 (relayed 30 November 2026):
- P1-FO1 · Forward-Only · CAT-010:29, :75 · motion-actuated outlet · superseded: CAT-010 now states the design's nozzle, port and coupled jet.
- P1-FO2 · Forward-Only · design §4 · edit the design rows · superseded: the design is the authority and is unedited.
- P1-FO3 · Forward-Only · TH-17, TH-35 · reliefs as cracking differences · superseded: no cracking in this slice; files restored.
- P1-FO4 · Forward-Only · gas contract · delete the refill refusal · applied (D11, P2).
- P1-G1 · Element-Free · D3 · name the gas-fed input · superseded: the design has no gas-fed input (D4, D5).
- P1-G3 · Element-Free · probe · present-untested rows · applied.
- P1-G4 · Element-Free · both contracts · rule record and eight answers · applied.
- P1-G5 · Element-Free · D5 · 4 m² area ceiling · applied (any positive area; G6).
- P1-G7 · Element-Free · G8 · comparison instant · applied.
- P1-B1 · Element-Free · 12.4 probe · speculative-contact citation · applied.
- P1-B2 · Element-Free · 12.4 probe · Balloon citation · applied.
- P1-B3 · Element-Free · CAT-010 §6 B6 · cite gas G5 · applied.
- P1-B4 · Element-Free · 12.4 retry wording · applied.
- P1-R4 · Element-Free · EL-037/038/040/042/045 · ownership lines · superseded: files restored; their lines are those specs' owners' to refresh.
- P1-VG1 · Verification Gap · gauge tolerance 0.25·Δp_c · superseded (no cracking).
- P1-VG2 · Verification Gap · ledger closure scale · superseded (no ledger split; D10 reads).
- P1-VG3 · Verification Gap · energies from committed poses · applied (gas tolerances; 12.4 B13).
- P1-VG4 · Verification Gap · B13 no-strike bound · applied: the contract now uses CAT-010's exact zero.
- P1-VG5 · Verification Gap · B4 window · applied (window from `NoFlow` at rest).
- P1-VG6 · Verification Gap · light-load control, damping polarity · applied (Tennis-ball control; one coefficient, so no polarity).
- P1-VG7 · Verification Gap · B8 literals · applied.
- P1-VG8 · Verification Gap · G2 at Δp_c · superseded (no cracking).
- P1-VG9 · Verification Gap · G6 refusals and bounds · applied (conformed refusals).
- P1-VG10 · Verification Gap · G5 coordinate held · applied.
- P1-VG11 · Verification Gap · replay comparisons · applied for G7; B9 and B10 carried to the 12.4 R6 replan.
- P1-VG12 · Verification Gap · G4 self-contradictory control · applied.

Review pass 2 (six layers, coordinator-relayed reports):
- P2-FO1 · Forward-Only · envelope conductance law beside throat law · superseded: the design states the port law and the nozzle law as separate rows; this slice follows both.
- P2-FO2 · Forward-Only · CAT-010:68 "not a continuous-work input" vs D3 · superseded: CAT-010:68 conformed; D3's gas input deleted.
- P2-FO3 · Forward-Only · "committed expansion work" alias · superseded: CAT-010 B13 now names piston work and the coupled-source payment.
- P2-FO4 · Forward-Only · design single damping vs directional · resolved by the design: one coefficient (D7).
- P2-FO5 · Forward-Only · second occurrence kind · resolved: threshold node per sensors §2, no new event kind.
- P2-FO6 · Forward-Only · epics *Jets* reach vs D3 · superseded: the Airflow Source row declares reach; the epics sentence differs and is not followed (epics unedited by owner instruction).
- P2-FO7 · Forward-Only · "optional" cracking difference · superseded (design restored).
- P2-N1 · Element-Free · thrust-scaled reach unowned · superseded (reach declared per the design).
- P2-N2 · Element-Free · CAT-010 §4 vs D3 · superseded (as P2-FO2).
- P2-N3 · Element-Free · energy slack justified as float residue · applied: the 0.01 J allowance is the visibly-moved-ball floor.
- P2-N4 · Element-Free · G2 at Δp_c = 0 · superseded.
- P2-N5 · Element-Free · G5(b) undefined distance · applied (more than the chamber's full travel).
- P2-N6 · Element-Free · 12.4 B4 gauge and window · applied in part (no gauge assertion; window from `NoFlow`); detail carried to R6.
- P2-N7 · Element-Free · B13 control text mismatch · applied (contract matches CAT-010).
- P2-N8 · Element-Free · 12.4 D2/D5 applicability · carried to R6.
- P2-N9 · Element-Free · TODO owner-decision citation · coordinator's (`TODO.md`).
- P2-N10 · Element-Free · candidate verification plan · coordinator's.
- P2-BH1 · Blind · thrust term never binds · superseded (no gas-fed source).
- P2-BH2 · Blind · jet reaction stated twice · still applies, for P3: this slice applies nozzle thrust to the chamber's carrier; `ENGINE-REACTION-THRUST` owns any unloaded airflow reaction; the two must not both act on one body.
- P2-BH3 · Blind · "gains mass only through a path" vs boiling · superseded (sentence not in the design).
- P2-BH4 · Blind · kinetic-energy bound preconditions · superseded (bound removed).
- P2-BH5 · Blind · epics *Jets* reach · superseded (as P2-FO6).
- P2-BH6 · Blind · CAT-010 jet input kind · superseded (CAT-010 conformed).
- P2-BH7 · Blind · CAT-010 §5 force mapping stale · applied (CAT-010:73).
- P2-BH8 · Blind · B6 claim wider than proof · carried to R6 (with P2-VG9, P2-VG14).
- P2-BH9 · Blind · CAT-010 §8 "Shape" starting rules · carried to R6 and the coordinator (records question).
- P2-BH10 · Blind · B13 terms · superseded (CAT-010 B13 conformed).
- P2-BH11 · Blind · TH-17/TH-35 absolute derivations · superseded (files restored).
- P2-BH12 · Blind · epics cracking terms · superseded (restored).
- P2-BH13 · Blind · "owner decision C3" source · superseded (TH edits restored).
- P2-EC1–EC5 · Edge Case · gas-fed source cases (reversed exit, dead thrust term, shared path, double reaction, `Vacuum`) · superseded except EC4 (as P2-BH2) and EC5 (the coupled source in `Vacuum` gets zero through the existing pressure scale, consistent with the design).
- P2-EC6 · Edge Case · empty store 0/0 pressure · applied: an empty store reads P = 0 and the nozzle and port pass exact zero (G2).
- P2-EC7 · Edge Case · two zero-pressure sides · applied (exact zero).
- P2-EC8 · Edge Case · mixture with m = 0 · outside this slice (no mixtures).
- P2-EC9 · Edge Case · invalid crack, area, C_d · applied for area and conductance (G6); crack superseded.
- P2-EC10, EC11 · Edge Case · crack clamp; boil vs path rule · superseded.
- P2-EC12 · Edge Case · overshoot to V ≤ 0 · applied (G6 limits; G1 large-chamber stability test).
- P2-EC13 · Edge Case · intake in `Vacuum` · applied (D3).
- P2-EC14 · Edge Case · jitter bursts at rest · carried to R6 (B4 window from `NoFlow`; bound flow speed is zero at rest).
- P2-EC15–EC19 · Edge Case · epics, TH and EL-038 wording · superseded (files restored).
- P2-VG1 · Verification Gap · B10 mid-travel sample · carried to R6.
- P2-VG2 · Verification Gap · B4 gauge and window · carried to R6 (window applied).
- P2-VG3 · Verification Gap · G3 expected residual · superseded (G3 is now refill).
- P2-VG4 · Verification Gap · G4 held-receiver impulse check · still applies for P3: assert the coupled source's granted impulse against its F.
- P2-VG5 · Verification Gap · `force`/`reach`/`width` behaviour · carried to R6.
- P2-VG6 · Verification Gap · cracking off-Standard · superseded.
- P2-VG7 · Verification Gap · one-way per path · applied (nozzle inward and port outward exactly zero).
- P2-VG8 · Verification Gap · D6 stability scale · applied (G1 large-chamber test).
- P2-VG9 · Verification Gap · B6 stroke count under carrier · carried to R6.
- P2-VG10 · Verification Gap · ledger closure width · superseded.
- P2-VG11 · Verification Gap · exact Reset of derived charge · applied for G7 (reference = first committed read); B9 carried to R6.
- P2-VG12 · Verification Gap · positive floors · applied for the gas rows; B2, B7, B13 carried to R6.
- P2-VG13 · Verification Gap · G5 zero-work wording · applied (matrix and table both ≤ 0.01 J).
- P2-VG14 · Verification Gap · B6 compression source · carried to R6.
- P2-VG15 · Verification Gap · G8 tolerance wording · applied ("whichever is larger").
- P2-VG16 · Verification Gap · build-only parameters · carried to R6.
- P2-VG17 · Verification Gap · G1 P4 tolerance · still applies for P3.
- P2-IA1 · Intent Alignment · design document edited · resolved: restored; the design is the authority.
- P2-IA2 · Intent Alignment · R4/R5 order and CAT-010 §8 order · applied (R list reordered; CAT-010:110 in delivery order).
- P2-IA3 · Intent Alignment · approver of the gas answers changed · resolved by the owner correction (planning gate P3).
- P2-IA4 · Intent Alignment · EL specs exceeded the request · resolved (restored).
- P2-IA5 · Intent Alignment · starting rules after replan · carried to R6 and the coordinator (as P2-BH9).
- P2-IA6 · Intent Alignment · G5(b) contradiction · applied (as P2-VG13).
- P2-IA7 · Intent Alignment · R3 sub-slices lack contracts · still applies: the store-record slice has no contract yet; owner the ENGINE-GAS-NETWORK planner.
- P2-IA8 · Intent Alignment · publication not done · coordinator's.

### Close note (planning, supersedes the close notes above)

Draft, conformed to `docs/design`. Unresolved: P1 and P2 unpublished; P3 independent planning audit not run, with P2-BH2, P2-VG4 and P2-VG17 to settle there. Owner: root coordinator (P2 and P2-IA7: the ENGINE-GAS-NETWORK planner).

## E10 — Planning text that differs from docs/design and stays unedited (30 November 2026)

The owner's correction makes `docs/design` controlling and kept `epics.md` restored to `0c95d0a5`, so the following planning text now differs from the conformed contracts and is left unedited by instruction. Each is known and owner-sanctioned for this candidate, not a new contradiction; owners are named for a later alignment.
- **K1** · `_bmad-output/planning-artifacts/epics.md:4132` (Story 12.4 *Depends on*) · names `ENGINE-GAS-NETWORK` as owner of "prismatic directional damping and the prismatic stroke observation" · design: one damping coefficient, threshold node in `ENGINE-SIGNAL-NODES` · owner: epics owner.
- **K2** · epics Story ENGINE-GAS-NETWORK, *Prismatic additions* bullet · per-direction damping and a repeatable stroke occurrence · design differs as K1 · owner: epics owner.
- **K3** · epics ENGINE-GAS-NETWORK *Deletes* · "the single slider damping coefficient" and "the one-shot revolute-only travel observation as a separate kind" · design keeps one coefficient (constraints §2 row 5) and the one-shot `CoordinateTravelReached` (sensors §1, §3) · owner: epics owner.
- **K4** · epics ENGINE-GAS-NETWORK *Jets* bullet · "an airflow source fed by a gas path whose force and reach are declared functions of committed thrust" · design's Airflow Source row has no gas-fed input and declares reach · owner: epics owner.
- **K5** · epics `ENGINE-SIGNAL-NODES` *Unblocks* (line 5060) and `ENGINE-PARAMETER-BOUND-FRAMES` *Unblocks* (line 5096) · do not list CAT-010, though Bellows now depends on their threshold row and committed-state binding · owner: epics owner.
- **K6** · `docs/planning/elements/readiness/engine-stories-index.md` §3 (line 143) and §1 counts · map ENGINE-PRISMATIC-STROKE-OBSERVATION and CAT-010's damping and stroke rows to ENGINE-GAS-NETWORK · owner: coordinator (index maintainer).
- **K7** · `docs/planning/requirements.md#current-cat-010` · "The obsolete scripted stroke/ideal-force implementation is not the model" · CAT-010 §5 now reads the design's coupled source as a declared coupling under the general airflow law, not a scripted stroke; the requirement text stands · owner: coordinator (requirements owner).
- **K8** · gas D6 · the design's canonical empty state m = V = U = 0 read as the inventory read, with V(x) as separate geometry, gives V a second meaning · design-silent; added to the P3 list beside P2-BH2, P2-VG4 and P2-VG17.

Citation repair in this entry's change (advisor review): CAT-010 lines 29 and 63 now attribute the one-way refill port to gas D3 and the prismatic coordinate coupling to gas D4 rather than to the design, and the 12.4 contract's O2 no longer claims design support. CAT-010 stays at 180 lines.

### Close note (planning, supersedes the close notes above)

Draft, conformed to `docs/design`. Unresolved: P1 and P2 unpublished; P3 independent planning audit not run, with P2-BH2, P2-VG4, P2-VG17 and K8 to settle there; K1–K7 wait for their owners. Owner: root coordinator (P2 and P2-IA7: the ENGINE-GAS-NETWORK planner).

## E11 — Review pass 3 triage (30 November 2026)

Handled coordinator message (30 November 2026): six-layer review pass 3 on the conformed candidate (`/private/tmp/claude-501/-Users-aidan-dev-personal-tim/d2e511f9-1eda-45d8-9529-f95d8471e6e2/tasks/wvvicb3r5.output`), with triage rules: `docs/design` is the authority; owned-file defects are repaired now; stale text outside the owned files is listed, not edited; register and `TODO.md` items are the coordinator's. Every write was Anvil-validated before writing (full content for the gas contract, exact diffs or search/replace otherwise), every result `allow`. `docs/design` and the nine restored files are unedited.

**Jet payment.** No §4-listed Airflow Source input fits the Bellows: a self-contained store would pay the jet from stored energy rather than the strike (free energy against B13), electrical demand needs a supply the part does not have, and the coupled input names a revolute shaft that the part does not have. D4 therefore stays, labelled "extension decided from game intent", owned by `ENGINE-GAS-NETWORK`, and listed as open item O-3 for P3. One coordinate reference replaces `RevoluteConstraintId`; one connectedness rule (every declared port linked, vacuous with none) covers the Fan and the Bellows.

**Triage** (verdict: fix, reject, out-of-scope; "where" names the fixed location):
- P3-BH1 · blind · CAT-010:29/:63/:68, 24u · prismatic coupling beyond the design · fix: D4 labelled an extension with owner (gas contract D4, O-3; CAT-010:29, :63, :68, :72; 12.4 Always); 24u wording to coordinator.
- P3-BH2 · blind · CAT-010:97, :99 · B13 lost the gas-transfer check; two costs unstated · fix: B13 adds nozzle mass = chamber loss + port admission (0.5 %); CAT-010:74 states the two costs; 12.4 B13.
- P3-BH3 · blind · CAT-010:30 · re-arm level undefined · fix: asserts at −0.05 m, re-arms at −0.01 m, pulse on assert only (CAT-010:30; 12.4 B5, item 3).
- P3-BH4 · blind · CAT-010 §8, :7, :18 · order and missing prerequisites · fix: §8 now lists R0–R6 in delivery order with S6e–S6g, run length, connection materials, liquid and thermal; :7 and :18 place capability instances inside the programme.
- P3-BH5 · blind · 24t vs CAT-010:16, palette, roadmap · fix CAT-010:16 ("323 is reserved for EL-223"); 24g/24t and other files out-of-scope (X6, X7; coordinator).
- P3-BH6 · blind · CAT-010:31, :99, :134 · "port" ambiguity · fix: "internal refill port", "no connection ports" (CAT-010:29, :31, :63, :99, :134; gas D3).
- P3-BH7 · blind · batch-d.md, epics.md:4132 · linked text contradicts CAT-010 · out-of-scope (X1, X3).
- P3-BH8 · blind · CAT-010:18, :109 · "in flight", "already started" · fix: "Blocked"; "the R6 replan starts under the rules current at R6" (also 12.4 slice identity).
- P3-BH9 · blind · CAT-010:65 · `SignalContractValues.cs:15` vs the spec's `8d1d68aa` baseline · fix: cited `:13`, the line at `8d1d68aa`.
- P3-BH10 · blind · CAT-010:97 · 0.5 J unexplained · fix: about 1 % of a 1 m Bowling-ball strike (≈ 55 J), below a visible gain (CAT-010:97; 12.4 Tolerances).
- P3-EC1 · edge · D2, D3 · overshoot past ambient · fix: per-substep cap at the mass that brings P to P_amb (D2, D3; G2, G3).
- P3-EC2 · edge · Tennis-ball and uncompressed exact zeros vs soft stop · fix: Tennis-ball control asserts no pulse and constant outward mass from the first tick at rest (CAT-010 B4; 12.4 B4). "Uncompressed emits exact zero" kept for B2: the 8 N preload holds the plate on its stop, so no compression occurs.
- P3-EC3 · edge · D4/D5 gate · fix: allowance nonzero only when u > 0 and the coordinate moves in sense that substep; u = 0 gives zero (D4, D5, G4).
- P3-EC4 · edge · undeclared source fields · fix: `FlowSense` `Diverging`, origin and axis, power cap 1000 W declared (CAT-010:29); ambient reaction is `ENGINE-REACTION-THRUST`'s and open item O-1.
- P3-EC5 · edge · re-arm sign · fix (as P3-BH3).
- P3-EC6 · edge · 3.1–4.1 N load band · fix: B4 boundary control "some flow, zero pulses" (CAT-010 B4; 12.4 B4 with a 3.6 N load).
- P3-EC7 · edge · port connectability · fix (as P3-BH6).
- P3-EC8 · edge · "implements that row exactly" · fix: gas Intent/Approach now says "follows §4, with recorded decisions and one extension".
- P3-EC9 · edge · V_ref and A not in CAT-010 · fix: CAT-010:29 gives V_ref 0.784 m³ and A 1.104 m² (*proposed*).
- P3-EC10 · edge · batch-d.md, engine-stories-index.md:72 · out-of-scope (X1, X2).
- P3-VG1 · verification gap · D10 reads untested · fix: G1 `PistonWorkReadEqualsTheStoresEnergyChange`; G4 payment checks against coordinate energy loss and receivers' work.
- P3-VG2 · verification gap · nozzle thrust untested · fix: G2 `NozzleThrustPushesItsCarrierOpposite` (no-receiver case; O-1 governs the receiver case).
- P3-VG3 · verification gap · port-law oracle · fix: G3 `PortFlowFollowsConductanceTimesPressureDifference` and ρ_amb·ΔV_swept within 0.5 %.
- P3-VG4 · verification gap · refill silence · fix: 12.4 B5 asserts zero payment, unchanged nozzle mass and ≤ 0.01 J receiver work during return; CAT-010 B5.
- P3-VG5 · verification gap · B13 no-strike exact zero on computed energy · fix: exact zero on the payment read and nozzle mass; computed receiver energy ≤ 0.01 J (CAT-010 B13; 12.4 B13).
- P3-VG6 · verification gap · G1 energy growth undefined · fix: conserved quantity named, max over 2 s ≤ 0.05 J above start.
- P3-VG7 · verification gap · G8 mass basis · fix: cumulative discharged mass within 2 %, with reason.
- P3-VG8 · verification gap · CAT-010 B4, B5, B8 lack the contract's controls · fix: copied into CAT-010 rows.
- P3-VG9 · verification gap · G2 table lacks zero swept volume · fix.
- P3-VG10 · verification gap · G7 Reset reference · fix: the committed read after construction and before the first tick, fixture at rest.
- P3-IA1 · intent · D4 presented as design · fix (as P3-BH1).
- P3-IA2 · intent · C3 has no tracked home · fix: K9 below and the contracts' O3/C3 lines name the root coordinator; deferred-work entry X5 to coordinator.
- P3-IA3 · intent · store-record prerequisite unowned · fix: P2 and R3 owner root coordinator; open item O-5; tracking row X8 to coordinator.
- P3-IA4 · intent · starting rules · fix (as P3-BH8).
- P3-IA5 · intent · run-log scope stale · out-of-scope: coordinator's scope entry (nine paths, tier reason).
- P3-IA6 · intent · 24t outside intent · out-of-scope: coordinator's register.
- P3-FO1 · forward-only · second connectedness rule or sibling identity · fix: one coordinate reference, one connectedness rule; Fan declaration and tests in owned scope; G6 admits a portless input (D4).
- P3-FO2 · forward-only · two payers, two reactions · fix in part: one funding path stated (Always), one reaction per jet stated with the choice as O-1, "One jet model" removed (CAT-010:72 now "Jet model"; 12.4 Always), B13 a single chain with the two costs named. Rejected in part: P3 keeps the nozzle as the design's gas outlet and the coupled source as the receivers' payer because §4's Chamber & Nozzle row states both a nozzle and a u for the Bellows jet; merging them would need a gas-fed input the design does not list.
- P3-FO3 · forward-only · D6 "one rule" with two readings of V · fix: claim dropped; open item O-4.
- P3-FO4 · forward-only · stale derivation citations · fix: gas decisions cite E3 "Chamber stiffness" only, E9, E11; 12.4 item 3 cites E11, E12.
- P3-EF-G1 · element-free · D4 not design-silent · fix (as P3-BH1).
- P3-EF-G2 · element-free · unresolved items missing from the contract · fix: open items O-1 to O-5 in the contract, answer 8 and P3.
- P3-EF-G3 · element-free · answer 7 omits the superseded symbol · fix: answer 7 names the `RevoluteConstraintId` field and the revolute-only load path.
- P3-EF-G4 · element-free · D8 citation and Relax behaviour · fix: physics core §4 `#solver-model`; own row, row 5 unchanged, compliant in Solve and Relax.
- P3-EF-B1 · element-free · no coordinate-speed observation · fix: committed coordinate-speed read added to D10 and both probes (owner `ENGINE-GAS-NETWORK`).
- P3-EF-R1 · element-free · 24u overclaim · out-of-scope: coordinator (wording below).
- P3-EF-R2 · element-free · scope and provenance, 24t source, TODO vs sprint status · out-of-scope: coordinator.
- P3-EF-R3 · element-free · K1–K7 durability · out-of-scope: deferred-work entry X1–X4 to coordinator.
- P3-EF-N1 · element-free · non-protocol probe marks · fix: "present"; "excluded; owner `ENGINE-PARAMETER-BOUND-FRAMES`".
- P3-EF-N2 · element-free · "In flight and blocked" · fix (as P3-BH8).
- P3-EF-N3 · element-free · E215 receipt identity · out-of-scope: S6d run log (coordinator).

**K9 (adds to E10).** `_bmad-output/planning-artifacts/epics.md:4807` (absolute cracking relief), `docs/planning/elements/TH-17-kettle.md` (:42, :86, :148, :181) and `docs/planning/elements/TH-35-coffee-pot-steam-vessel.md` (:40, :144) state absolute relief pressures against owner answer C3 (a difference across the path). Owner: root coordinator, for the ENGINE-GAS-NETWORK valves planning. Retry: that slice's planning gate.

**Out-of-scope list for `deferred-work.md` (coordinator):**
- X1 · `docs/planning/elements/readiness/batch-d.md:21, :49, :84, :114, :126, :135` · counts 4/0/3/2, GAS-NETWORK owns damping and stroke, "legacy plate-speed source is deleted", "no flow speed" · contradicts conformed CAT-010 · owner: readiness maintainer (coordinator); retry: Bellows R6 replan.
- X2 · `docs/planning/elements/readiness/engine-stories-index.md:72, :143` and §1 counts · stroke and damping owned by ENGINE-GAS-NETWORK (K6) · owner: coordinator; retry: before ENGINE-GAS-NETWORK planning.
- X3 · `_bmad-output/planning-artifacts/epics.md:4132` and the ENGINE-GAS-NETWORK *Prismatic additions*, *Deletes* and *Jets* bullets (K1–K4) · per-direction damping, stroke occurrence, gas-fed source · owner: epics owner; retry: before ENGINE-GAS-NETWORK planning.
- X4 · epics *Unblocks* of `ENGINE-SIGNAL-NODES` (line 5060) and `ENGINE-PARAMETER-BOUND-FRAMES` (line 5096) omit CAT-010 (K5) · owner: epics owner.
- X5 · K9 above (C3 consumers) · owner: root coordinator; retry: valves planning.
- X6 · `docs/planning/elements/readiness/palette-allocation.md:3, :33, :72, :133, :159` · "while EL-223 is paused" after 24t · owner: EL-223 slice or coordinator.
- X7 · `docs/planning/invest/vertical-delivery.md:9, :22` · "only repairs and tooling before the programme" after 24t · owner: coordinator.
- X8 · no tracking row or sprint key for the ENGINE-GAS-NETWORK store-record slice (P2, O-5) · owner: root coordinator; retry: before ENGINE-GAS-NETWORK starts.
- X9 · `docs/planning/requirements.md#current-cat-010` sentence on the obsolete scripted stroke (K7) · owner: requirements owner (coordinator).
- X10 · EL-037:100, EL-038:81, EL-040:86, EL-042:95, EL-045:158 still say no `spec-12-4-pneumatic-bellows.md` exists, and EL-042 says Story 12.4 owns the nozzle · owner: those specs' owners; retry: their slices.

**Register and TODO items for the coordinator:**
- 24u, exact claim: "The 12.4 and gas contracts and CAT-010 follow `docs/design/` at `0c95d0a5` as the controlling source. Decisions where the design is silent are recorded in the gas contract (D2 forward-only nozzle and per-substep cap, D3 one-way ambient port, D6 piston empty-state reading, D8 solve row, D9 constants). One decision goes beyond the design: D4 pays the Bellows jet through its prismatic slider coordinate, extending the Airflow Source row's revolute-only coupled input; it was decided from game intent, is owned by `ENGINE-GAS-NETWORK` and awaits that slice's planning gate. `docs/design/` is not changed."
- 24g: add "(lifted by 24t)"; 24t: cite its dated owner message instead of the absent EL-223 slice records.
- `TODO.md:45` says EL-223 is "in delivery" while `sprint-status.yaml:776` has `named-el-223: backlog`; align one of them.
- Append a scope entry to the 12.4 run log: the candidate's nine paths (two contracts, two run logs, CAT-010, completion ledger, owner-decision register, `TODO.md`, S6d run log) and the tier reason (narrower and missing probe rows; no `docs/design` edit).

### Close note (planning, supersedes the close notes above)

Draft, conformed to `docs/design` with the D4 extension recorded. Unresolved: P1 and P2 unpublished; P3 not run, with O-1 to O-5. Out-of-scope items X1–X10 and K9 wait for the coordinator. Owner: root coordinator.

## E12 — Review pass 4 items for this contract (30 November 2026)

Full pass-4 triage is in the 12.4 run log E14. For this contract, each write Anvil-validated first (`allow`):
- P4-FO1: G2's control no longer pre-decides O-1 ("the carrier's impulse equals the single reaction O-1 selects, for every receiver count including none"); D2 says "the carrier reaction is O-1's"; `NozzleThrustPushesItsCarrierOpposite` is provisional.
- P4-EF4: D4 says the row owner's scope "does not add input kinds". P4-EF5: the Always funding sentence applies to a chamber-fed jet.
- P4-VG1 to P4-VG6: not redesigned; appended to "Open items for the planning gate (P3)" with each reviewer's smallest fix, listed in `deferred:`, and the Verification section states that planned tests are provisional until P3.
- O-5 now cites the sprint key `engine-gas-network-store-record` (X8, repaired in this candidate).
- Correction to E11: P3-FO2's line said "One jet model" was removed; CAT-010:72 was renamed "Jet model", while CAT-010:118 keeps "one jet model" in the sense of the one §4 law, consistent with the upheld rejection.
- The out-of-scope list in E11 is superseded for X1, X2, X8 and X9 (repaired in this candidate) and for X6 and X7 (moved to the EL-223 slice); X3, X4, X10 and K9's epics/TH half stay restored under the owner's narrowing.

### Close note (planning, supersedes the close notes above)

Draft. Unresolved: P1 and P2 unpublished; P3 not run, with O-1 to O-5 and P4-VG1 to P4-VG6. Owner: root coordinator.

## E13 — Review pass 5 repair for this contract (30 November 2026)

P5-FO1 (Anvil `allow` before writing): the Always line's chamber-fed qualifier now covers only funding; a separate line states one reaction per jet and that O-1's answer is one carrier-reaction rule for every airflow source and nozzle, never selected by chamber feed, attached source or receiver count. Other pass-5 repairs are in the 12.4 run log E16.

---
title: 'Story 12.4: Pneumatic Bellows compression pulse (CAT-010)'
type: 'feature'
created: '2026-11-30'
status: 'blocked'
baseline_revision: 'not captured: planning only, re-derived at 0c95d0a5394c3f73d3658c39ac849b50f56b06d8; captured at dispatch from the published main that contains every prerequisite in the Code Map'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/planning/elements/CAT-010-bellows.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-engine-gas-network-axial-chamber.md'
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/design/constraints-drives-and-transmissions.md'
  - '{project-root}/docs/design/sensors-controllers-and-events.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: []
deferred:
  - { id: R6-carry, summary: 'Pass-2 test-plan findings on rows B2, B4, B6, B7, B9, B10, B13 and the parameters (P2-VG1, VG2, VG5, VG9, VG11, VG12, VG14, VG16, P2-N6, N7, N8, P2-EC14, P2-BH8, BH9, IA5) carried to the R6 replan', evidence: 'run log E11; gas run log E9', severity: medium }
  - { id: D4-conditional, summary: 'B1, B3 and B7 receiver work and the B5 and B13 payment clauses rest on gas D4 (pending O-3); settled at the R6 replan, never as a runtime-conditional assertion', evidence: 'review passes 4 and 5; run log E14, E16', severity: medium }
  - { id: P4-VG1-link, summary: 'B13 "piston work" means gauge work ∫(P − P_amb)·(−dV), positive under compression, the D10 read settled at gas P3 (P4-VG1)', evidence: 'review pass 5 verification gap; run log E16', severity: medium }
---

<intent-contract>

## Intent

**Problem:** CAT-010 Bellows has no package. The game needs a pump a falling ball can operate: actual inward compression of a sprung plate pushes air out of a side nozzle as a burst that moves light bodies and turns a Windmill, and the plate refills silently when the load lifts ([current-cat-010](../../docs/planning/requirements.md#current-cat-010), [sequence-task-312](../../docs/planning/requirements.md#sequence-task-312)).

**Approach:** A declaration-only package, `elements/Bellows/`, on published generic capabilities, following the design's Chamber & Nozzle law ([multi-domain simulation §4](../../docs/design/multi-domain-simulation.md#sealed-gas)): a prismatic slider with a declared spring rest position and one damping coefficient, a piston-coupled sealed chamber with a converging nozzle and an ambient refill port, an airflow source coupled to the slider coordinate whose flow speed is bound to the plate's inward speed, a threshold stroke observer and a continuous coordinate presentation driver. `docs/design/` at `0c95d0a5` is the controlling source; [CAT-010](../../docs/planning/elements/CAT-010-bellows.md) is the acceptance authority conformed to it.

## Boundaries & Constraints

**Always:**
- The jet follows the design's Chamber & Nozzle row: compression drives the chamber's gas out of the nozzle as mass, enthalpy and thrust, and the airflow source flows at 15 × the plate's committed inward speed (the design's u = −sliderSpeed × 15, declared as this package's binding). Its payment by the plate through the coupled coordinate is gas contract D4, an extension decided from game intent (§4 lists a revolute coupled input only), pending the gas planning gate: the plate pays through the resisting row on its coordinate, and in each substep the jet spends only what that row absorbed in the previous substep ([Multi-Domain §4](../../docs/design/multi-domain-simulation.md#4-conserved-fluid-gas-airflow--granular-subsystem)); receivers are funded by that one path, and piston work and the coupled payment are two separate costs to the plate.
- Declaration, art, parameters and footprint as CAT-010 §2 and §3: two bodies (static root, 0.5 kg dynamic plate), five box colliders, one prismatic slider (travel −0.4 to 0 m, 20 N/m, rest 0.4 m beyond the upper stop for 8 N preload, damping 4 N·s/m as its one coefficient, the design's refill damping), one chamber, one nozzle, one refill port, one coupled airflow source with one value binding, one threshold signal node, one fold presentation binding; parameters `force` (0, 40] N default 18, `reach` (0, 12] m default 5, `width` (0, 4] m default 0.85, refused out of range and build-only; palette order 330, category Power; no ports.
- `force` is the airflow source's force F; `reach` and `width` bind the cone (Airflow Source row).
- Folds are bound art scaled Y = (0.71 + q)/0.71 from committed travel q and stay inside their two fold colliders at both travel ends; the plate art is the plate body's pose; removing art changes no physics.
- Rows B1–B13 run the production simulation through authoring, compiler, worker, committed reads, presentation and save-load. Browser qualification stays pending for the post-catalogue phase.
- The [game-fidelity policy](../../docs/delivery-workflow.md#game-fidelity) and [float rules](../../docs/testing-guidance.md#float-comparison-and-effort-rules): "no emission" is exact zero outward mass; no held depth, tick or trajectory is asserted; stall guard 10 s game time for one impact and its transport (CAT-010 §6).

**Never:**
- An engine branch, event kind, constant or presentation mapping named for this package; a phase machine, callback or per-part update ("held" and "refilling" are what the slider, the nozzle and the port do).
- Any restoration of the legacy `parts/BellowsPart.cs`; the gain 15 and 4 N·s/m live only in this package's declaration.
- A second damping coefficient, alias, fallback, migration or compatibility path.
- Changing another part's settings to make B3 pass (CAT-010 §8 "Disqualified if").
- A `GasOut` port (a later `ENGINE-GAS-NETWORK` consumer slice; [sequence-task-393](../../docs/planning/requirements.md#sequence-task-393)); Chimes integration before Story 14.4 (B11).

## I/O & Edge-Case Matrix

Rows are CAT-010 §6 as conformed to `docs/design`.

| Row | Given / when / then | Control and boundary |
|---|---|---|
| B1 | A Bowling ball falls on the plate; a Balloon, then a Tennis ball, on the jet axis crosses a target plane | missed strike; rotated part |
| B2 | The same compression with no receiver still discharges gas through the nozzle | uncompressed emits exact zero |
| B3 | Default Bellows, Windmill joined to a Conveyor by a Mechanical link: cargo starting at X = 1 passes X = 2.5 | miss, Wall in the jet, Mechanical link removed; default settings only |
| B4 | A held load, or two loads at once, give one stroke (one threshold crossing pulse) and no continuing flow | actual side and underside contacts emit exact zero; a Tennis ball resting on the plate (0.56 N, below the 3.1 N that lifts the plate off its stop) gives no pulse and no outward mass once at rest; a load in (3.1, 3.9] N set down at rest compresses the plate less than 0.05 m even with its ≈ 19 % overshoot: some flow, zero pulses |
| B5 | Refill through the port is silent; an obstruction limits it; a second press counts again (the threshold re-arms at travel −0.01 m) | a new load meets the rising plate without passing through; no jet payment and no receiver work during the return (conditional on gas D4) |
| B6 | Five orientations pump along local +X; carrier motion alone pumps nothing | moving and turning carrier: proven by the gas contract's dynamic-base row G5(b) (owner answer O2) |
| B7 | Several receivers share one burst; a blocked one gets none | exhausted chamber |
| B8 | `force` 0 or 41, `reach` −1, 0 or 12.5, `width` 0 or 5 and non-finite values are refused atomically | the admitted end points |
| B9 | Reset restores poses, the rested plate and zero strokes; save then load replays | pause, step, resume |
| B10 | Plate and folds follow committed travel; removing art changes no physics | both ends of travel |
| B11 | The burst rings Wind chimes; a Wall silences them (Story 14.4) | blocked path |
| B12 | Every drawn solid has its collider; the folds stay inside their two colliders at both ends of travel | a control fixture whose bound art leaves its collider fails |
| B13 | One Bowling-ball strike: receivers' total work ≤ the coupled source's committed payment ≤ the striker's lost kinetic plus potential energy − the chamber's committed piston work + 0.5 J; and nozzle outward mass = chamber mass lost + port mass admitted, within 0.5 % of the chamber's starting gas mass; the payment terms hold if the gas planning gate accepts D4 | no strike: payment read ≤ 0.01 J, nozzle outward mass exactly zero, and no receiver moves more than 1 mm |

</intent-contract>

## Code Map

**Ownership and checkout.** Planning owner: the Claude Code planning session of 30 November 2026 (coordinator's dispatch; run log E1). Checkout `.claude/worktrees/bellows-12-4` at `0c95d0a5394c3f73d3658c39ac849b50f56b06d8`, clean at entry. No implementation owner is dispatched; a fresh owner is named at dispatch. Baseline is captured then. Policy: this checkout's published revision.

**Controlling source.** `docs/design/` on the published main that contains the documentation slice `docs-autonomy-closure` (pinned at `0c95d0a5` on 30 November 2026; repinned by coordinator ruling, 8 December 2026, with the gas contract, for Multi-Domain §4's shaft-paid allowance) (multi-domain §4 Airflow Source, SealedGas and Chamber & Nozzle rows; constraints §2 row 5; sensors §2 Threshold Node; animation §2.2 coordinate handles) controls wherever CAT-010, the epics or this contract differ (owner, 30 November 2026).

**Slice identity.** Story 12.4, sprint key `12-4-pneumatic-bellows-compression-pulse`, CAT-010 (owner key CAT-010-I). Single element slice, engine tier (below). It is blocked; the R6 replan starts under the rules current at R6.

**Planned owned scope** (revalidated at the replan):
- `elements/Bellows/Bellows.csproj`, `BellowsElementDeclaration.cs`, `bellows.tscn`, `icon.svg` — declarations, art and bindings only.
- `CuriousContraptions.slnx` — one project line.
- `CuriousContraptions.tests/BellowsIntegrationTests.cs`, `BellowsAdmissionTests.cs`, `BellowsArtworkTests.cs` — rows B1–B10, B13.
- `CuriousContraptions.tests/VisibleSolidColliderTests.cs` — the general bound-art matcher class, its failing control and the `bellows` row (B12), unless `ENGINE-ART-SOLIDITY` has published first.
- `docs/planning/elements/CAT-010-bellows.md`, `_bmad-output/implementation-artifacts/sprint-status.yaml` — status records at publication.
- Not edited: derived registration lists (S3, done); `docs/coverage/catalogue-elements.json` already holds the `bellows` entry.
- This planning-records candidate (30 November 2026) also edits, to conform them to `docs/design` and this contract: `docs/planning/elements/readiness/batch-d.md`, `docs/planning/elements/readiness/engine-stories-index.md`, `docs/planning/elements/readiness/completion-ledger.md` (FU-06), `docs/planning/requirements.md` (`current-cat-010`) and `_bmad-output/implementation-artifacts/sprint-status.yaml` (the store-record key); run log E14.

### Capability probe

Read-only probe by the planning owner at `0c95d0a5`, recomputed against `docs/design` (run log E2, E11).

| Capability | Mark | Evidence or owner |
|---|---|---|
| Slider with stops and a spring | present | `PrismaticSliderDescriptor` (`CuriousContraptions.Abstractions/MechanicalContractValues.cs:104`); `SliderInstanceTests.ThePlateHoldsItsLowerAndUpperStops` (`SliderInstanceTests.cs:61`) |
| One declared damping coefficient (constraints §2 row 5) | present | `PrismaticSliderDescriptor.Damping` (`MechanicalContractValues.cs:110`); `WorkshopPhysicsLawPrismaticTests.DeclaredDampingRemovesEnergyComparedWithTheSameStopFreeSpring` (`:71`) |
| Spring rest position beyond the upper stop (constraints §2 row 5) | missing | descriptor has stiffness, damping and starting compression only (`MechanicalContractValues.cs:100-114`). Owner: `ENGINE-JOINT-KINDS` (R4) |
| Store record with a piston-coupled volume | narrower | isobaric envelope only (`GasCouplingValues.cs:22`). Owner: `ENGINE-GAS-NETWORK` store-record slice (R3a) |
| Piston chamber, converging nozzle, internal refill port, prismatic coordinate airflow input (D4 extension) and committed coordinate-speed read | missing | Owner: `ENGINE-GAS-NETWORK`, [gas contract](spec-engine-gas-network-axial-chamber.md) (R3b) |
| Flow speed bound to committed coordinate speed (u = −sliderSpeed × 15 as package data) | narrower | flow speed is a declared value (`AirflowValues.cs:46`). Owner: `ENGINE-PARAMETER-BOUND-FRAMES` committed-state binding (R4) |
| Threshold on coordinate travel with re-arm and crossing pulses (sensors §2) | missing | no threshold node kind (`CuriousContraptions.Abstractions/SignalContractValues.cs:15`). Owner: `ENGINE-SIGNAL-NODES` threshold row (R2) |
| Continuous prismatic travel as a presentation driver (animation §2.2) | narrower | continuous `CommittedRevoluteAngle` and discrete `CommittedPrismaticPhase` only (`ElementPresentation.cs:33-34`); `PresentationRouteTests.DriverRuleMatrix` (`:112`). Owner: `ENGINE-CAPABILITY-INSTANCES` (R1) |
| Cone field, occlusion, shared receivers | present | `ConicalAirflowTests.ConeHasOpenAxialAndRadialBoundaries` (`:9`); `AirflowRuntimeTests.MovingSolidOcclusionIsResampledBeforeTransfer` (`AirflowGeneralityTests.cs:13`) |
| Balloon and Tennis ball as airflow receivers | present | `FanGuidanceTests.ExistingPayloadsReceivePaidLateralGuidanceOnlyWithEnabledFlow` (`FanGuidanceTests.cs:18`, Balloon cases `:12-13`); `ElectricalConeGuidesFallingTennisToReceiverWithMatchedControls` (`:132`) |
| Rotor driving a Conveyor through a Mechanical link | present | `WindmillIntegrationTests.PaidShaftTransportsRemoteCargoAndReverseStagesControlDirection` (`:79`) |
| Generic lifecycle | present | `CatalogueIntegrationTests.EveryAdmittedDeclarationRetainsAuthoredStateAcrossRunResetSaveLoad` (`:273`) |
| Speculative contact for a fast ball on a body | present | `WorkshopPhysicsLawRestitutionTests.ABallReflectsOffCurvedFeaturesAboutTheTouchNormalAtEverySpeed` (`:272`); `PressurePlateTests.ContactLoadSensorTracker_CountsOnlyRestingContactsOnTheFace` (`:210`) |
| Visible-solid matcher accepting bound art inside listed colliders | narrower | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` (`:272`). Owner: this slice (CAT-010 §3), or `ENGINE-ART-SOLIDITY` |
| Package on a moving carrier (B6 control) | missing | the root is static (CAT-010 §2). Owner: gas row G5(b) proves it (owner answer O2) |
| Airflow occlusion candidates; resting plate sleep | missing | Owners: `ENGINE-SPATIAL-QUERIES`, `ENGINE-ISLANDS-SLEEP` (R1) |

Counts: 7 present, 4 narrower, 5 missing. Every narrower or missing row except the test-harness matcher and the carrier row changes a solver law, the ABI, the wire or a shared presentation contract, so each is its own engine slice published first (split rule).

**Delivery shape and review tier.** Single element. Engine tier: the matcher class is shared test-harness code, and narrower rows exist until the prerequisites publish.

**Applicable rules.** E1, E2, E4, E6, E7, E8, E9 and D1, D3, D4, D7 apply; E3, E5, D2, D5 and D6 are carried by the prerequisite slices. This record and the eight design answers close at the R6 replan.

### Prerequisites (each with owner and retry check; what Bellows depends on, not an order)

The [current programme](../../docs/planning/invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) alone sets when each runs.

- **R0** None: S6e, S6f and S6g are not Bellows capabilities.
- **R1** Engine programme orders 1–10, including `ENGINE-SPATIAL-QUERIES`, `ENGINE-ISLANDS-SLEEP` and `ENGINE-CAPABILITY-INSTANCES` (coordinate drivers whatever the joint kind) (owner decision 3a). Retry: done in `sprint-status.yaml` and the driver row exercised by a test.
- **R2** `ENGINE-SIGNAL-NODES` (its threshold row is the stroke observer); `ENGINE-STATE-DELTAS`, `ENGINE-RUN-LENGTH` and `ENGINE-CONNECTION-MATERIALS`, through `ENGINE-GAS-NETWORK`'s *Depends on*.
- **R3** `ENGINE-GAS-NETWORK`: (a) store record; (b) the gas contract (chamber, nozzle, port, prismatic coordinate input). Owner: root coordinator (the store-record slice has no contract yet: gas open item O-5). Retry: each published with its probe row re-marked present.
- **R4** `ENGINE-JOINT-KINDS` spring rest position and `ENGINE-PARAMETER-BOUND-FRAMES` committed-state binding. Retry: each exercised by a test on main.
- **R5** None: `ENGINE-LIQUID` and `ENGINE-THERMAL` are not Bellows capabilities.
- **R6** Story 12.4 replanned from published main at its campaign first-use slot (levels 71–80; CAT-010 §7; owner decision 24a).

The directional-damping and new-stroke-event slices of the previous plan are gone: the design states one damping coefficient and a threshold signal node (run log E11).

### Owner answers (30 November 2026)

- **Controlling source:** `docs/design/` as the Controlling source paragraph pins it wins; CAT-010 is conformed to it.
- **O1** Prerequisites run in roadmap order after S6e–S6g and the engine programme.
- **O2** B6's moving-carrier control is proven by gas row G5(b), because the static root cannot ride a carrier.
- **O3** Gas contract C1 (rename) and C2 (one slice) stand; C3 does not arise under the design's nozzle and port laws and stays open against `epics.md:4807`, TH-17 and TH-35, owned by the root coordinator (gas run log E11, K9).
- **O4** Bellows replans at its campaign first-use slot.

**Carried to the R6 replan.** The review pass-2 test-plan findings on this contract's rows (B4 window, B10 mid-travel sample, B13 controls and positive floors, B6 stroke count under carrier and compression source, `force`/`reach`/`width` behaviour, B9 Reset reference, build-only parameters) are listed by ID in run log E11.

## Tasks & Acceptance

**Execution after R0–R6 and replanning:**
- `elements/Bellows/` — declare bodies, colliders, slider (rest position, one damping coefficient), chamber (V_ref, A), nozzle (throat area), refill port (conductance), coupled airflow source (sense, F ← `force`, reach, width, flow-speed binding with gain 15), threshold node, fold binding and art per CAT-010 §2–3.
- Test files above — B1–B10, B12, B13 with their controls.
- Records — CAT-010 status and sprint status.

**Acceptance Criteria:**
- Given published R1–R5, when B1–B10, B12 and B13 run through production interfaces, then each outcome and control holds (B11 is Story 14.4's).
- Given any prerequisite unpublished or the planning audit not passed, when implementation is requested, then the slice stays blocked.

## Implementation Notes

Eight design answers (element-free design §6), restated and closed at the R6 replan:
1. **Behaviour:** B1–B10, B12, B13 now; B11 in Story 14.4.
2. **Reusable:** slider joint law, the design's piston chamber, nozzle and port laws, the coupled airflow source, the committed-state binding, the threshold node and the coordinate driver; no new law here.
3. **Declared:** CAT-010 §2 values, including its proposed data (V_ref 0.784 m³, A 1.104 m², throat 0.05 m², port conductance 0.1 kg/(s·Pa), power cap 1000 W, `FlowSense` `Diverging`, threshold asserting at travel −0.05 m and re-arming at −0.01 m, gain 15), are starting values for the replan (run log E11, E12).
4. **Execution:** declaration → bundle admission → compiled rows → gas step and solve → committed reads and threshold pulses → fold binding.
5. **Ownership:** simulation owns plate, gas and strokes; the animation worker writes only the fold scale; Reset restores authored poses, ambient charge and zero strokes.
6. **Generality:** the prerequisite slices prove their laws on non-Bellows declarations; this slice adds scenarios only.
7. **Deleted:** nothing in the tree; CAT-010's "in flight" note is replaced.
8. **Uncertain:** R0–R6; whether the default 18 N burst carries B3's cargo is the replan's gameplay finding.

## Spec Change Log

- 30 November 2026: re-derived from the 21 November draft at `0c95d0a5` (run log E1); E6 corrections; owner answers (E7); review pass 1 repairs (E9).
- 30 November 2026: conformed to `docs/design` as the controlling source (owner correction; run log E11): one damping coefficient, the design's jet law, threshold stroke observer, recomputed probe and prerequisites.
- 30 November 2026: review pass 3 repairs (run log E12): D4 cited as an extension, B4/B5/B13 controls and conservation clause, proposed values, rules at R6, R3 owner, C3 tracking.

## Review Triage Log

- No independent planning audit on this revision. Review passes 1–3 are dispositioned in run log E11 and gas run log E9 and E11.

## Verification

### Acceptance-to-test table

All tests are planned, not executed.

| Row | Planned test | Control and boundary |
|---|---|---|
| B1 | `BellowsIntegrationTests.ImpactPropelsEachDeclaredReceiver` | missed strike; rotated part; Balloon and Tennis ball |
| B2 | `BellowsIntegrationTests.UnloadedCompressionActuallyDischarges` | uncompressed: exact zero outward mass |
| B3 | `BellowsIntegrationTests.DefaultBurstTransportsBeltCargo` | miss; Wall; link removed; defaults only |
| B4 | `BellowsIntegrationTests.HeldAndSharedLoadsDoNotRepeatEmission` | once the plate is at rest (speed below 0.01 m/s) and the nozzle regime is `NoFlow`, cumulative outward mass is exactly constant and the crossing-pulse count stays one for 2 s; side and underside contacts: exact zero outward mass and no pulse; resting Tennis ball: no pulse, and outward mass constant from the first tick at rest; 3.6 N load set down at rest: positive outward mass, zero pulses |
| B5 | `BellowsIntegrationTests.ObstructedReturnAndSecondPressRemainPhysical` | obstruction removed lets the plate finish; a second load contacts the rising plate; a re-press before travel reaches −0.01 m gives no new pulse; with a receiver in the cone during a free return (conditional on gas D4): payment read exactly zero, nozzle outward mass unchanged, receiver's computed work ≤ 0.01 J |
| B6 | `BellowsIntegrationTests.LocalCompressionIsCarrierIndependent` | five orientations; moving and turning carrier by the gas contract's G5(b) tests (O2) |
| B7 | `BellowsIntegrationTests.OneBurstPaysEveryExposedBranch` | blocked branch exact zero; exhausted chamber |
| B8 | `BellowsAdmissionTests.InvalidInputsPreserveInstalledConstruction` | literals `force` 0 and 41, `reach` −1, 0 and 12.5, `width` 0 and 5, NaN and ±∞ refused; `force` 40, `reach` 12, `width` 4 and the smallest positive f32 admitted |
| B9 | `BellowsIntegrationTests.AuthoredResetAndFreshLoadReplay` with the generic lifecycle test | pause, step, resume |
| B10 | `BellowsArtworkTests.CommittedPlateAndFoldsSharePhysicalTravel` | both travel ends; art removed |
| B11 | `ChimesIntegrationTests.BellowsBurstRingsOnlyClearReceiver` (Story 14.4) | blocked path |
| B12 | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` (`bellows` row, bound-art class) | control fixture with escaping bound art fails |
| B13 | `BellowsIntegrationTests.ABurstNeverPaysMoreThanTheStrike` | strike: the chain and the gas mass balance; receivers' computed energy ≥ 0.01 J; no strike: payment read ≤ 0.01 J, nozzle outward mass exactly zero, no receiver displaced more than 1 mm |

**Tolerances.** B13 energies are computed by the test from committed poses and velocities; the plate's payment to the airflow source and the piston work are committed reads. The +0.5 J allowance (CAT-010) is about 1 % of a Bowling ball dropped 1 m onto the plate (4 kg × 9.81 × 1.4 m ≈ 55 J): a free-energy defect larger than that is a visible gain. "Piston work" is gauge work ∫(P − P_amb)·(−dV), positive under compression, the D10 read whose meaning gas P3 settles (P4-VG1). The 0.01 J receiver floor is the energy that lifts a Tennis ball 2 cm, a visible effect; with no strike, a receiver displaced by no more than 1 mm shows no visible motion, and a payment read up to 0.01 J (the same visible-effect energy) allows stop-contact jitter while the plate rests on its stop, rather than requiring an exact zero the soft stop cannot guarantee. The gas mass balance uses 0.5 % (F6). Positions by functional clearance (target plane, X = 2.5); absolute pressure and mass per the gas family (F6). Exact: zero outward mass, pulse counts, IDs, enums, authored Reset.

**Commands (implementation, not planning):** E9 maintainability gate, matching compiler builds, affected tests with `--no-build --no-restore`, one full local round under `caffeinate -i` with `Skipped: 0`, normal hooks; six-layer Auto review and exact-SHA SnapshotApproval before publication.

## Auto Run Result

Status: blocked. Blocking conditions: R1–R4 unpublished; independent planning audit not run. Owner: root coordinator (R3 included). Retry: replan at R6 from published main once R1–R4 are published.

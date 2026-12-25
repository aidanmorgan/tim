# CAT-010 · bellows — element spec

**Current delivery (24 October 2026):** [CAT-010 delivery owner](../../../_bmad-output/planning-artifacts/epics.md#catalogue-slice-ownership). Apply the [package/bundle architecture](../../design/architecture-and-isolation.md) and [native unit/integration acceptance](../../testing-guidance.md); browser qualification is deferred until every named element passes.

One current text, repaired 22 November 2026 after the Batch D audit, against checkout `8d1d68aa`. Citations without `@` are `path:line` in that checkout; citations with `@a6c914e` are the legacy harvest and appear only in the closing appendix. Values marked *proposed* are starting values ([D1](../invest/delivery-batches.md#3-family-level-decisions)).

**Planning records.** Story 12.4's contract `_bmad-output/implementation-artifacts/spec-12-4-pneumatic-bellows.md` (status blocked) and its `ENGINE-GAS-NETWORK` prerequisite contract `_bmad-output/implementation-artifacts/spec-engine-gas-network-axial-chamber.md` (status draft) were re-derived on 30 November 2026 from main `0c95d0a5`; both cite this spec's rows, which are the acceptance authority. Both, and this spec, follow `docs/design/`, the controlling source wherever they differ (owner, 30 November 2026); the gas contract's decisions are drafts awaiting that slice's planning gate. **This spec is blocked on the engine programme (owner decision 3a, 22 November 2026)**, including `ENGINE-CAPABILITY-INSTANCES` for the continuous prismatic-travel presentation driver (coordinator decision 29), and then on `ENGINE-SIGNAL-NODES` for the stroke threshold, on `ENGINE-GAS-NETWORK`, which owns the sealed chamber, the nozzle, the refill port and the plate-coupled airflow input (engine design audit, section 6 item 13), on `ENGINE-JOINT-KINDS` for the plate spring's declared rest position and on `ENGINE-PARAMETER-BOUND-FRAMES` for the jet's speed binding (section 4), and, through `ENGINE-GAS-NETWORK`'s *Depends on*, on `ENGINE-STATE-DELTAS`, `ENGINE-RUN-LENGTH` and `ENGINE-CONNECTION-MATERIALS` (§8). When each runs is the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers)'s alone. The chamber and nozzle law is carried by `ENGINE-GAS-NETWORK`, not by a separately named slice. Several values below are defined only when that story's contract passes planning, and are marked so. Repaired 23 November 2026 after the second audit (`docs/planning/elements/readiness/audits/reaudit-group-1.md`, CAT-010).

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| CAT ID / kind | CAT-010 · `bellows` |
| Requirement anchor | [CAT-010](../requirements.md#current-cat-010) with [sequence-task-312](../requirements.md#sequence-task-312); owner key [CAT-010-I](../invest/current-consumers.md#cat-010-i) |
| Disposition | To deliver as a single element (Story 12.4). No named identity maps to it; [EL-042 Air nozzle](EL-042-air-nozzle.md) is a distinct element |
| Planned package | id and catalogue key `bellows`, directory `elements/Bellows/`, category `ElementCategory.Power`. Palette order: 330 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md); 323 is unused) |
| Capability row | [general-engine-element-map, CAT-010](../general-engine-element-map.md) |
| Status | Blocked. No package exists. Blocked on the engine programme (owner decision 3a), in particular `ENGINE-SPATIAL-QUERIES` and `ENGINE-CAPABILITY-INSTANCES` (the continuous prismatic-travel presentation driver; coordinator decision 29) (`ENGINE-ISLANDS-SLEEP` is delivered, `f28772b1`); then `ENGINE-SIGNAL-NODES` (the stroke threshold), `ENGINE-GAS-NETWORK` (store record; chamber, nozzle, refill port, plate-coupled airflow input), `ENGINE-JOINT-KINDS` (the plate spring's declared rest position) and `ENGINE-PARAMETER-BOUND-FRAMES` (the jet's speed binding) (section 4), and the capability dependencies of §8; when each runs is the current programme's |

## 2. Declaration

Closest delivered shapes: the Springboard's sprung slider plate and the Balloon's gas store. Interfaces: `ISliderElement` (`CuriousContraptions.Abstractions.Mechanical/MechanicalContracts.cs:20`), `ISceneGeometryElement` (`CuriousContraptions.Abstractions/SceneGeometry.cs:10`), and the sealed-chamber, nozzle and refill-port interface that the gas prerequisite adds (none exists today), all following [multi-domain simulation §4](../../design/multi-domain-simulation.md#sealed-gas).

| Item | Declaration |
| --- | --- |
| Body 0, static root | base box 1.5 × 0.16 × 1.2 m at (0, −0.4, 0); nozzle box 0.45 × 0.19 × 0.24 m at (0.73, −0.12, 0); lower fold box 1.2 × 0.31 × 0.92 m at (0, −0.165, 0) (*proposed*). Material restitution 0, friction 0.3, rolling resistance 0, threshold 0.1 m/s (*proposed*: as the Windmill's support, `elements/Windmill/WindmillElementDeclaration.cs:25`) |
| Body 1, dynamic plate | plate box 1.4 × 0.12 × 1.1 m, centre (0, 0.45, 0) at rest; upper fold box 1.2 × 0.40 × 0.92 m centred 0.26 m below the plate centre (*proposed*). Mass 0.5 kg; solid-box moments of the plate (0.051, 0.132, 0.082) kg·m²; material restitution 0, friction 0.3, rolling resistance 0, threshold 0.1 m/s |
| Slider | prismatic along local +Y, travel −0.4 to 0 m, collision between the two bodies disabled; spring 20 N/m whose declared rest position lies 0.4 m beyond the upper stop, so it pushes the plate against that stop with 20 × 0.4 = 8 N at travel 0 (the plate and upper fold weigh 0.5 × 9.81 = 4.9 N, so the plate rests on the stop; with no preload it would sag 4.9 ÷ 20 = 0.245 m of the 0.4 m travel); damping 4 N·s/m, the one declared coefficient of the spring row (the package-declared refill damping of the design: [constraints §2](../../design/constraints-drives-and-transmissions.md#declaration-data) row 5, multi-domain §4 Chamber & Nozzle row) |
| Chamber and nozzle | the design's Chamber & Nozzle law (multi-domain §4): one sealed gas store whose volume is piston-coupled to the slider coordinate, V(x) = V_ref + A·x with V_ref 0.784 m³ at rest and A 1.104 m² (the fold footprint; *proposed*), with adiabatic piston effort; one converging nozzle at (0.96, −0.12, 0) along local +X (throat area 0.05 m², *proposed*; regime `NoFlow`/`Subsonic`/`Choked`) that emits mass, enthalpy and thrust; one internal refill port from the ambient boundary under the design's port law (conductance 0.1 kg/(s·Pa), *proposed* for a free return in about 1 s; ambient is its fixed source: gas contract D3, a decision where the design is silent); and one airflow source with `FlowSense` `Diverging`, origin at the nozzle and axis local +X, whose flow speed is bound to the plate's committed inward speed × 15 (the design's u = −k_u·ẋ, with the ratio k_u = 15 declared here as package data) and which is paid through an ideal nonreversing coupling to the slider coordinate (gas contract D4, *pending O-3*: a design extension decided from game intent, since §4 lists a revolute coupled input only; owned by `ENGINE-GAS-NETWORK`), so it flows only on inward motion. Its cone is `reach` long with outlet radius 0.126 m, the radius of the throat's 0.05 m², and terminal radius `width`; `force` is its force F; its power cap is 1000 W (*proposed*, above F·u at the fastest plausible stroke so F governs). Units and ambient follow the pneumatic conventions ([EL-039](EL-039-air-reservoir.md) F1 and F2); the gas constants are the gas contract's D9 |
| Stroke observer | one Threshold signal node on the slider's committed travel ([sensors §2](../../design/sensors-controllers-and-events.md)): it asserts when travel falls to −0.05 m and re-arms when travel rises back to −0.01 m (both *proposed*), emitting one crossing pulse on each assert only; no new event kind; added by `ENGINE-SIGNAL-NODES`; its consumer is row B4's "one stroke" |
| Footprint | 2 bodies, 1 moving, 1 prismatic constraint, 1 threshold signal node, 1 internal ambient refill port. No connection ports, no electrical node |

| Parameter | Kind | Unit | Min | Max | Default | Editor policy |
| --- | --- | --- | --- | --- | --- | --- |
| `force` | Real | N | smallest positive f32 | 40 | 18 | reject; build-only |
| `reach` | Real | m | smallest positive f32 | 12 | 5 | reject; build-only |
| `width` | Real | m | smallest positive f32 | 4 | 0.85 | reject; build-only |

`force` is (0, 40] as the legacy part's; `reach` and `width` have the Fan's ranges (`elements/Fan/FanElementDeclaration.cs:23`–`:24`). Presentation: `Visual/Plate` is the physical plate body; `Visual/Folds` scale Y = (0.71 + q) / 0.71 for committed travel q. Catalogue: title "Bellows"; description: "Press the spring-loaded top plate to squeeze a burst of air from the side nozzle. Heavy loads hold it down; lifting them lets it refill. Solid obstacles block the burst."

## 3. Art and solidity

| Node | Mesh and colour | Class | Moved by |
| --- | --- | --- | --- |
| `Base` | box, navy `#293954` | solid: box collider | nothing |
| `Nozzle` | box, gold `#e8b764` | solid: box collider | nothing |
| `Mouth` | navy disc r 0.095 m printed flush on the nozzle's end face | decorative: printed flat | nothing |
| `Plate` | box, cream `#fff8e9` | solid: box collider on the plate body | the plate body's pose |
| `Pad` | gold 0.7 × 0.35 m patch printed flush on the plate's top face | decorative: printed flat | the plate body's pose |
| `Folds` | five cyan `#66b8c9` folds with cream rims, all within 1.2 × 0.92 m | bound art inside the two fold colliders (see below) | the travel binding |

**How the folds stay solid.** The two fold boxes meet exactly at rest (0.31 + 0.40 = 0.71 m, the gap between base and plate) and overlap as the plate descends, so the drawn stack is inside a collider at every travel and no collider reaches beyond it. The delivered art test matches each collider to one solid or hollow art node and fails on any collider left over (`CuriousContraptions.tests/VisibleSolidColliderTests.cs:237`–`:286`), so it cannot pass these two boxes as written. The slice therefore adds one general class to that matcher, stated without reference to any part: **bound art that stays inside its listed colliders at both ends of its binding's travel**; the listed colliders are then matched to that art and are not left over. The accordion is kept, as [DESIGN.md](../../design/visual-and-ux-design.md) "Bellows" and the 12.4 contract's row B10 ask (this spec's resolution under the owner's standing delegation, 22 November 2026: a general matcher class, not a redrawn part). Icon: a folded pump with a side spout. At a glance it differs from the Springboard by the accordion and the side nozzle.

## 4. Engine capabilities

| Capability | Mark | Evidence or owner |
| --- | --- | --- |
| Slider with stops and a spring | present | `PrismaticSliderDescriptor` (`CuriousContraptions.Abstractions/MechanicalContractValues.cs:104`); `SliderInstanceTests.ThePlateHoldsItsLowerAndUpperStops` (`CuriousContraptions.tests/SliderInstanceTests.cs:61`) |
| A slider spring with a declared rest position beyond its upper stop (the plate's 8 N preload) | missing | `PrismaticSliderDescriptor` declares stiffness, damping and starting compression only, with the spring's rest at travel 0 (`CuriousContraptions.Abstractions/MechanicalContractValues.cs:100`–`:114`). Owner: `ENGINE-JOINT-KINDS` (the declared spring rest position: owner decision 6, coordinator decisions 21 and 25) |
| Cone field, occlusion, shared receivers | present | `IAirflowSourceElement` (`MechanicalContracts.cs:45`); `ConicalAirflowTests.TheJetIsAsWideAsItsOutletAndEndsAtItsReach` (`CuriousContraptions.tests/ConicalAirflowTests.cs:9`), `AirflowRuntimeTests.MovingSolidOcclusionIsResampledBeforeTransfer` (`CuriousContraptions.tests/AirflowGeneralityTests.cs:13`) |
| Rotor driving a Conveyor downstream through a Mechanical link | present | `WindmillIntegrationTests.PaidShaftTransportsRemoteCargoAndReverseStagesControlDirection` (`CuriousContraptions.tests/WindmillIntegrationTests.cs:79`) |
| Generic lifecycle | present | `CatalogueIntegrationTests.EveryAdmittedDeclarationRetainsAuthoredStateAcrossRunResetSaveLoad` (`CuriousContraptions.tests/CatalogueIntegrationTests.cs:273`) |
| A sealed gas store piston-coupled to a prismatic coordinate with committed store, work and coordinate-speed reads (row B13), a converging nozzle that emits with no receiver, an internal refill port to ambient (multi-domain §4), and an airflow coordinate input on a prismatic coordinate (gas contract D4, a design extension: the design names a revolute shaft) | missing | `ENGINE-GAS-NETWORK`, the one owner of the chamber and nozzle law (engine design audit, section 6 item 13; it also removes the sphere-only store coupling, audit E10). Today's gas store is an isobaric envelope only (`GasRuntimeTests.FiniteOutflowChangesOneMassAndShapeWithoutThrustOrChangingDrySpinInertia`, `CuriousContraptions.tests/GasRuntimeTests.cs:151`), and the airflow coordinate input takes a revolute coordinate only (`CuriousContraptions.Abstractions/AirflowValues.cs:54`–`:55`). The flow-speed binding to committed coordinate speed is `ENGINE-PARAMETER-BOUND-FRAMES`' committed-state binding |
| Slider damping, one declared coefficient (constraints §2 row 5) | present | `PrismaticSliderDescriptor.Damping` (`CuriousContraptions.Abstractions/MechanicalContractValues.cs:110`); `WorkshopPhysicsLawPrismaticTests.DeclaredDampingRemovesEnergyComparedWithTheSameStopFreeSpring` (`CuriousContraptions.tests/WorkshopPhysicsLawPrismaticTests.cs:71`) |
| A threshold on a coordinate's committed travel with a re-arm level and crossing pulses (sensors §2) | missing | `SignalNodeKind` has no threshold node (`CuriousContraptions.Abstractions/SignalContractValues.cs:13`): `ENGINE-SIGNAL-NODES` (its threshold row) |
| Continuous prismatic travel as a presentation driver | narrower | only the discrete `CommittedPrismaticPhase` exists (`CuriousContraptions.Abstractions/ElementPresentation.cs:31`). Owner: `ENGINE-CAPABILITY-INSTANCES` (coordinate drivers whatever the joint kind; coordinator decision 29). Element-free text: "a presentation driver reads a prismatic coordinate's committed travel as a continuous value" |

Counts: 5 present, 0 untested, 1 narrower, 3 missing. The chamber row belongs to `ENGINE-GAS-NETWORK` (with the speed binding from `ENGINE-PARAMETER-BOUND-FRAMES`), the threshold to `ENGINE-SIGNAL-NODES`, the continuous travel driver to `ENGINE-CAPABILITY-INSTANCES` and the spring rest position to `ENGINE-JOINT-KINDS`; see the [batch summary](readiness/batch-d.md). The jet follows the design's Chamber & Nozzle law, except that its payment through the plate's coordinate is the gas contract's D4 extension (*pending O-3*); the chamber's gas leaves through the nozzle.

## 5. Behaviour and numbers

- **Jet model.** The design's Chamber & Nozzle law ([multi-domain simulation §4](../../design/multi-domain-simulation.md#sealed-gas)): compression drives the chamber's gas out of the nozzle as mass, enthalpy and thrust, and the airflow source on the nozzle axis flows at 15 × the plate's committed inward speed (the design's value). Its payment through the plate's coordinate is gas contract D4 (*pending O-3*), a design extension decided from game intent; receivers are funded by that one path, and which single reaction the jet applies to its carrier is settled at the gas slice's planning gate. It is a declared coupling under the general airflow law, not a scripted stroke or an ideal force (requirement row), and `docs/design` controls where the wording differs (owner, 30 November 2026).
- **Parameters under that law.** `reach` and `width` are the cone's length and terminal radius, as on the Fan. `force` is the airflow source's force F, the upper bound on the push the jet gives its receivers.
- **Plate.** The spring pushes back with 8 + 20c N at compression c, damped at 4 N·s/m. Compressing the gas (piston work) and paying the coupled jet are two separate costs to the plate. A held load rests on the plate once the nozzle has vented the chamber toward ambient; the residual values are the engine slice's to state. A heavy striker (the Bowling ball) pumps and holds the plate down; a light one barely moves it. Row B4 asserts one stroke and no continuing flow, not a depth.
- **Held and refill.** The jet flows only on inward motion: its bound flow speed is zero at rest and on return, and the coupling is nonreversing, so a resting load drives no jet; the nozzle passes no inward flow and the chamber refills silently through its ambient port. Obstructed refill means a real contact limits the plate's return; removing it lets the plate finish.
- **Default 18 N** (*proposed*) is twice the Fan's 9 N because a burst is short. Whether it carries row B3's cargo is that slice's finding.
- No optical or acoustic read is involved; the stroke threshold's crossing pulse is committed in its tick.

## 6. Acceptance

The 12.4 contract's rows with its planned tests. Stall guard: 10 s of game time for one impact and its transport, chosen from the longest chain (fall, burst, spin-up, belt travel of 1.5 m). "No emission" is exact zero outward mass. No held depth is asserted.

| Row | Given / When / Then | Planned test | Control and boundary |
| --- | --- | --- | --- |
| B1 | A Bowling ball falls on the plate; a Balloon, then a Tennis ball, crosses a target plane on the jet axis | `BellowsIntegrationTests.ImpactPropelsEachDeclaredReceiver` | missed strike; rotated part |
| B2 | The same compression with no receiver still discharges gas | `BellowsIntegrationTests.UnloadedCompressionActuallyDischarges` | uncompressed emits zero |
| B3 | Default Bellows, and a Windmill joined to a Conveyor by a Mechanical link: cargo starting at X = 1 passes X = 2.5 | `BellowsIntegrationTests.DefaultBurstTransportsBeltCargo` | miss, Wall in the jet, Mechanical link removed; default settings only |
| B4 | A held load, or two loads at once, give one stroke and no continuing flow | `BellowsIntegrationTests.HeldAndSharedLoadsDoNotRepeatEmission` | side and underside contacts emit zero; a resting Tennis ball (0.56 N, below the 3.1 N that lifts the plate off its stop: the 8 N preload less the plate's 4.9 N weight) gives no pulse and no outward mass once at rest; a load in (3.1, 3.9] N set down at rest compresses the plate less than 0.05 m even with its ≈ 19 % overshoot (ζ ≈ 0.47): some flow, zero pulses |
| B5 | Refill is silent; an obstruction limits it; a second press counts again | `BellowsIntegrationTests.ObstructedReturnAndSecondPressRemainPhysical` | a new load meets the rising plate without passing through; no jet payment and no receiver work during the return (the payment clause holds if the gas planning gate accepts D4); a re-press before travel reaches −0.01 m gives no new pulse |
| B6 | Five orientations pump along local +X; carrier motion alone pumps nothing | `BellowsIntegrationTests.LocalCompressionIsCarrierIndependent` | moving and turning carrier: proven by the gas contract's dynamic-base row G5, because this part's root is static (owner decision O2, 30 November 2026) |
| B7 | Several receivers share one burst; a blocked one gets none | `BellowsIntegrationTests.OneBurstPaysEveryExposedBranch` | exhausted chamber |
| B8 | `force` 0 or 41, `reach` −1, 0 or 12.5, `width` 0 or 5 and non-finite values are refused atomically | `BellowsAdmissionTests.InvalidInputsPreserveInstalledConstruction` | the admitted end points |
| B9 | Reset restores poses, the rested plate and zero strokes; save then load replays | `BellowsIntegrationTests.AuthoredResetAndFreshLoadReplay`, plus the generic lifecycle test | pause, step, resume |
| B10 | Plate and folds follow the committed travel; removing art changes no physics | `BellowsArtworkTests.CommittedPlateAndFoldsSharePhysicalTravel` | both ends of travel |
| B11 | The burst rings Wind chimes; a Wall silences them | `ChimesIntegrationTests.BellowsBurstRingsOnlyClearReceiver`, run in Story 14.4 | blocked path |
| B12 | Every drawn solid has its collider, and the folds stay inside their two colliders at both ends of travel | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` with a `bellows` row and the new bound-art class; a control fixture whose bound art leaves its collider fails | both ends of travel |
| B13 | One Bowling-ball strike on the plate: receivers' total work ≤ the coupled source's committed payment ≤ the striker's lost kinetic plus potential energy − the chamber's committed piston work (gauge work ∫(P − P_amb)·(−dV), positive under compression, settled at gas P3) + 0.5 J (0.5 J is about 1 % of a 1 m strike, below a visible gain); and the gas is conserved: nozzle outward mass = chamber mass lost + port mass admitted, within 0.5 % of the chamber's starting gas mass (EL-039 F6); the payment terms hold if the gas planning gate accepts D4 | `BellowsIntegrationTests.ABurstNeverPaysMoreThanTheStrike` | no strike: payment read ≤ 0.01 J (about the energy that visibly lifts a Tennis ball 2 cm, 0.057 kg × 9.81 × 0.02 ≈ 0.011 J, so stop-contact jitter below it moves nothing visibly), nozzle outward mass exactly zero, and no receiver moves more than 1 mm (no visible motion) |

Every criterion of the requirement row maps to a row: explicit force, reach and width (B8); plate, collider and folds agree (B10, B12); side and miss (B4, B6); held compression (B4); obstructed refill and silent return (B5); repeated cycles (B5); blocked jet (B3, B7); default-distance rotor (B3) and chime (B11); removed Mechanical link (B3); conserved gas and nozzle transfer and physical work (B13; `current-cat-010` and `sequence-task-312`). There is no connection port (the refill port is internal), so no wrong-kind connection case. Chrome recipe: post-catalogue.

## 7. Integration

Works with Bowling ball, Basketball, Tennis ball, Balloon, Windmill, Conveyor, Wall (all delivered) and Wind chimes ([CAT-069](CAT-069-wind_chimes.md), planned later; B11 waits for it). Campaign: first use in levels 71–80, reuse 91–100 and 136–150 ([campaign reservations](../invest/campaign-reservations.md)); no level places it today. Coverage binding: catalogue key `bellows` in `docs/coverage/catalogue-elements.json`. Lesson-fixture story (S8) only where a level pre-places it.

**A later slice, not Story 12.4.** Charging an air reservoir from the Bellows ([sequence-task-393](../requirements.md#sequence-task-393); [EL-039](EL-039-air-reservoir.md)) needs a port this declaration does not have. The first `ENGINE-GAS-NETWORK` consumer slice adds a `GasOut` Fluid output on the chamber.

## 8. Delivery

- **Shape.** One element slice, blocked; the R6 replan starts under the rules current at R6.
- **Prerequisites (the 12.4 contract's R1–R4; Bellows's capability dependencies only, not an order).** Each takes its place in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers), which alone sets when it runs. Registration derivation (published, `06ac9aa2`); the engine programme (owner decision 3a), including `ENGINE-SPATIAL-QUERIES`, `ENGINE-ISLANDS-SLEEP` (delivered, `f28772b1`) and `ENGINE-CAPABILITY-INSTANCES` (the continuous prismatic-travel driver, coordinator decision 29); `ENGINE-SIGNAL-NODES` (the coordinate-travel threshold that is the stroke observer); `ENGINE-STATE-DELTAS`, `ENGINE-RUN-LENGTH` and `ENGINE-CONNECTION-MATERIALS`, through `ENGINE-GAS-NETWORK`'s *Depends on*; `ENGINE-GAS-NETWORK` (its store record, and the chamber, nozzle, refill port and plate-coupled airflow input of the slice contract `spec-engine-gas-network-axial-chamber.md`); `ENGINE-JOINT-KINDS` (the declared spring rest position) and `ENGINE-PARAMETER-BOUND-FRAMES` (the committed-state binding of the jet's flow speed). Bellows is replanned (R6) from the published main that contains them all, at its campaign first-use slot (section 7).
- **Files.** Adds `elements/Bellows/` (`Bellows.csproj`, `BellowsElementDeclaration.cs`, `bellows.tscn`, `icon.svg`) and `BellowsIntegrationTests.cs`, `BellowsAdmissionTests.cs`, `BellowsArtworkTests.cs` under `CuriousContraptions.tests/`; one line in `CuriousContraptions.slnx`; in `VisibleSolidColliderTests.cs` the bound-art matcher class, its control and one table row. Registry, bundle, palette, capacity and impact membership are derived ([registration derivation](../../../_bmad-output/implementation-artifacts/spec-registration-derivation.md)); until [S3](../../../_bmad-output/implementation-artifacts/spec-s3-remaining-per-package-lists.md) lands it also edits that contract's five test-side lists.
- **Disqualified if** replanning finds that the chamber or nozzle law needs the package's identity, or that the default burst cannot carry B3's cargo without changing another part's settings. The first is an engine finding; the second is a gameplay finding for the owner of the 12.4 contract.

## 9. Open questions

None open in this spec. Row B6's moving-carrier control is proven by the gas prerequisite's dynamic-base row G5, which the 12.4 contract cites, because the static root cannot ride a carrier (owner decision O2, 30 November 2026). The gas prerequisite's decisions follow `docs/design` and await its planning gate. Resolved:

1. Model: one jet model, the Chamber & Nozzle law of `docs/design/multi-domain-simulation.md` §4, the controlling source (owner, 30 November 2026); it replaces this spec's 22 November resolution.
2. Receivers: both are required, a Balloon or Tennis ball (B1) and the rotor and belt (B3); chimes in Story 14.4 (B11).
3. Striker: the Bowling ball.
4. Obstructed refill: a real contact limits the return (B5).
5. Story order: after Windmill and Conveyor.
6. Folds: two box colliders and a general bound-art matcher class (section 3).
7. Pad and mouth printed flush; root restitution 0 (a pump base should not bounce cargo).

## Engine conformance

Against the owner's conformance addendum of 22 November 2026 (element-free engine gate in [AGENTS.md](../../../AGENTS.md); design contracts D1–D7 in `_bmad/custom/element-free-engine-design.md`). **Verdict: conforms on paper; buildable only after the engine programme, `ENGINE-SIGNAL-NODES` (the stroke threshold), `ENGINE-GAS-NETWORK`, `ENGINE-PARAMETER-BOUND-FRAMES` (the speed binding), `ENGINE-CAPABILITY-INSTANCES` (the travel presentation driver) and `ENGINE-JOINT-KINDS` (the spring rest position), with the roadmap-order predecessors of §8 before it.**

1. **Declaration data only.** A declaration class, a scene and an icon. The spring and its damping, the chamber, the nozzle, the refill port, the airflow source with its speed binding and the stroke threshold are each one declared row. There is no phase machine and no per-part update: "held" and "refilling" are what the slider, the nozzle and the port do.
2. **Generic laws.** Plate motion: the prismatic joint law with declared stops, spring and damping, and ordinary contact. Pressure, discharge and refill: the design's sealed-store, piston-chamber, nozzle and port laws on that joint's coordinate, general capabilities any package can declare. Push on receivers: the conical airflow field, paid through the coupled coordinate (gas D4, *pending O-3*), its flow speed bound to committed coordinate speed. "One stroke": a threshold signal node with a declared re-arm.
3. **Layers.** Colliders: five hidden box proxies (base, nozzle, lower fold on the root; plate, upper fold on the plate body). Visuals: the nodes of section 3; none is a collider. Animation: one binding scales `Visual/Folds` from committed travel and writes nothing back.
4. **One-way flow and typing.** The folds read committed travel; physics never reads them. Parameters are f32 with typed units.
5. **Flat state.** 2 bodies (1 static, 1 dynamic); 5 box colliders; 1 prismatic joint with one spring row (with a declared rest position and one damping coefficient); 0 drives; 1 gas chamber store; 1 nozzle; 1 internal refill port; 1 airflow source with one value binding; 1 threshold signal node; 0 connection ports and 0 supply nodes; 0 new event kinds; 1 presentation binding and 1 body-pose mapping. All fixed at compile time.
6. **Performance.** Five boxes; the two fold boxes exist so the drawn stack is solid, not for looks. The cone is bounded (reach at most 12 m, terminal radius at most 4 m); its occlusion candidates come from `ENGINE-SPATIAL-QUERIES`. A heavy ball arriving fast on a 0.12 m plate relies on the engine's speculative contacts (Story 1.5). A resting plate sleeps with its island under `ENGINE-ISLANDS-SLEEP`'s general rule (delivered, `f28772b1`; [Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) and then costs no mechanical solver time; the part adds no sleep rule. The gas law's cost per chamber is `ENGINE-GAS-NETWORK`'s to state.
7. **Tests are scenarios.** Rows B1–B13 (B11 in Story 14.4) run the production simulation; the prerequisite slices prove their laws on declarations that are not this package.

## Appendix: Historical evidence

Evidence of the legacy part at `a6c914e`, kept so the harvest stays traceable. Nothing here is a requirement, a tolerance or a design instruction; sections 1–9 are the spec. The legacy part used a scripted plate-speed force source; the current model is the design's Chamber & Nozzle law (section 5); legacy tick counts and error bounds in the cited files are history only.

| # | Fact | Citation |
| --- | --- | --- |
| 1 | Legacy geometry, mass, joint, spring, damping and nozzle position (values kept are in section 2) | `parts/BellowsPart.cs@a6c914e:L51-L106`, `L162-L180`; `parts/catalog/bellows.tres@a6c914e:L6-L12` |
| 2 | The part re-applied its spring and damper every substep and kept a phase machine in code: not the design | `parts/BellowsPart.cs@a6c914e:L118-L155` |
| 3 | Emission diagnostics were derived from compression, not from committed transfer: not the design | `parts/BellowsPart.cs@a6c914e:L133-L137` |
| 4 | The plate stayed within its travel and its art matched the solved plate (B10) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L58-L80` |
| 5 | Chain: striker, bellows, windmill, conveyor, cargo; missed, blocked and disconnected controls; Reset (B3, B9) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L82-L254` |
| 6 | A heavy striker bottomed and held the plate | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L132-L136` |
| 7 | A resting load held the plate; pushing it off let the plate refill with no emission; a second press counted again (B4, B5) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L256-L301` |
| 8 | A top impact worked in five orientations; emission along local X (B6) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L303-L336` |
| 9 | No energy was created | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L338-L370` |
| 10 | Only a top inward stroke pumped (B4) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L372-L397` |
| 11 | Two simultaneous loads counted one stroke (B4) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L399-L420` |
| 12 | Reset, save and load, and render calls did not change physics (B9, B10) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L422-L453` |
| 13 | The burst rang wind chimes; a Wall silenced them (B11) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L455-L490` |
| 14 | A second load met the returning plate without passing through (B5) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L492-L518` |
| 15 | Out-of-range and non-finite parameters were refused (B8) | `CuriousContraptions.tests/BellowsTests.cs@a6c914e:L520-L548` |
| 16 | Receivers took work only while the plate compressed (B2, B7) | `CuriousContraptions.tests/LinearAirflowSupplyTests.cs@a6c914e:L77-L120`; `CuriousContraptions.tests/AirflowConservationTests.cs@a6c914e:L13-L106` |
| 17 | A failed substep restored stroke history: a faulting-tick mechanism, not carried | `CuriousContraptions.tests/MechanicalRuntimeCheckpointTests.cs@a6c914e:L34-L76` |
| 18 | No level used the bellows | `docs/coverage/catalogue-elements.json` (empty fixture list) |
| 19 | Outward or zero force supplied nothing; disabled participation stopped transfer (B2) | `CuriousContraptions.tests/CompressionTransferSupplyTests.cs@a6c914e:L11-L56` |
| 20 | Compression was measured relative to the carrier, so carrier motion alone supplied nothing (B6) | `CuriousContraptions.tests/CompressionTransferSupplyTests.cs@a6c914e:L58-L90` |
| 21 | Non-finite or negative ratings and a zero port direction were refused | `CuriousContraptions.tests/CompressionTransferSupplyTests.cs@a6c914e:L92-L111` |
| 22 | An undefined participation value and a missing source or plate collider were refused | `CuriousContraptions.tests/CompressionTransferSupplyTests.cs@a6c914e:L113-L138` |

**Files harvested:**
- `parts/BellowsPart.cs`
- `parts/catalog/bellows.tres`
- `parts/scenes/bellows.tscn` (no element knowledge: script reference only)
- `reference/cpu/MachinePart.cs`
- `engine/PartArt.cs` (ring half-width convention)
- `engine/physics/PersistentContactPair.cs`
- `CuriousContraptions.tests/BellowsTests.cs`
- `CuriousContraptions.tests/LinearAirflowSupplyTests.cs`
- `CuriousContraptions.tests/AirflowConservationTests.cs`
- `CuriousContraptions.tests/MechanicalRuntimeCheckpointTests.cs`
- `CuriousContraptions.tests/CompressionTransferSupplyTests.cs`

Consulted, no bellows-specific knowledge (an unused sealed-gas and nozzle foundation at the baseline): `engine/physics/AdiabaticGasDischarge.cs`, `engine/physics/AxialGasGeometry.cs`, `engine/physics/AxialGasLoad.cs`, `engine/physics/AxialGasPotential.cs`, `engine/physics/ConvergingGasNozzle.cs`, `engine/physics/GasNozzleTransit.cs`, `engine/physics/GasPredictionWork.cs`, `CuriousContraptions.tests/AdiabaticGasDischargeTests.cs`, `CuriousContraptions.tests/AxialGasPotentialTests.cs`, `CuriousContraptions.tests/ConvergingGasNozzleTests.cs`, `CuriousContraptions.tests/GasNozzleTransitTests.cs`, `CuriousContraptions.tests/PhysicsGasNodeTests.cs`.

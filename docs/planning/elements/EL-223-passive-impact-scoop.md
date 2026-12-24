# EL-223 · Passive impact scoop — named-identity spec

> **Order: its place in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (owner decision 24w).** Its 30 November 2026 planning answers and owner decision 24x are in §6. The slice's [first planning step](#el-223-first-planning-step) ran on 19 December 2026: its design probe passed candidate C2. Review round 1 (20 December 2026) replaced it with candidate C3, which opens the floor and narrows the perch; sections 1, 2, 3 and 5 state C3. The slice contract is [spec-el-223-passive-impact-scoop.md](../../../_bmad-output/implementation-artifacts/spec-el-223-passive-impact-scoop.md).

**Current delivery (7 December 2026):** [EL-223 ledger entry](../invest/named-elements.md#element-223), ledgered 21 November 2026; no earlier spec and no legacy to harvest. Code is cited as `path:line` at published main `76bb6242`; abstraction files are cited by file name and live under `CuriousContraptions.Abstractions*/`. Values are f32; **proposed** values are starting values ([D1](../invest/delivery-batches.md#3-family-level-decisions)). Tests are native; browser qualification is pending.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-223 · Passive impact scoop · Mechanical |
| Requirement anchor | [todo-412](../requirements.md#todo-412) (`sequence-task-377`) |
| Ledger entry / owner | [element-223](../invest/named-elements.md#element-223); slice `named-el-223`, no earlier S owner |
| Disposition | **To deliver as a single element.** Not a family with EL-224: that part has a rope port, a latch and a trigger. Not a duplicate of the Impact lever: here the arriving ball is the one carried. |
| Planned package | id `passive_impact_scoop`, directory `elements/PassiveImpactScoop/` |
| Related | [CAT-034 Impact lever](CAT-034-impact_lever.md) (the package model: a static frame with one passive limited hinge), [EL-224 Counterweighted scoop catapult](EL-224-counterweighted-scoop-catapult.md) (distinct: a raised weight drives its cup), [EL-215 Damped cushion](EL-215-damped-cushion.md) (owns the run-up → scoop → elevated Pipe → cushion continuation under OD8) |
| Status | Published at `8dffd37c` on 20 December 2026 (slice `named-el-223`, SnapshotApproval Pass; [receipt](../../../_bmad-output/implementation-artifacts/spec-el-223-passive-impact-scoop.md#publication-receipt--20-december-2026)): package, native proof (`ImpactScoopTests`, rows A1–A10) and the coverage-reader change. Review round 1's ruling set the alignment tolerance at ±0.03 m and pins the ±0.05 m outcome as a boundary row (contract, Review Triage Log). Remote build, Pages artifact and deployment unverified; browser and release qualification pending until the post-catalogue E2E phase |

## 2. Declaration

Rewritten 19 December 2026 from the [adopted design](#el-223-adopted-design) and the design probe (§6), as delivered in `elements/PassiveImpactScoop/`. It follows the Impact lever's package: a static frame carrying one passive limited hinge. Geometry is in the scoop frame: origin at the pivot, metres, y up, z across the cup's depth.

- **Interfaces.** `IHingeElement` (`MechanicalContracts.cs:25`), `ISceneGeometryElement` (`SceneGeometry.cs:10`).
- **Frame (body 0, static).** Two feet, two posts and the crossbeam carry the pivot. They also carry the guide (twenty plates in two strips at z ±0.13, with their hangers and beams) and the perch (two rails whose inner edges stand at |z| 0.29, their end plates and beams). The [adopted design](#el-223-adopted-design) lists the guide's boxes; C3 changes are below.
  - **Open floor (C3).** Feet 0.9 × 0.1 × 0.175 at (−0.25, −1.35, ±0.5625), under the posts only. The floor under the swing's whole sweep is open (0.95 m between the feet), so a ball that leaves the cup's front falls clear below the part.
  - **Perch (C3).** Rails 0.38 × 0.03 × 0.05 at (0.0556, −0.3625, ±0.315), turned 5° about z so they fall towards the end plates; their tops run from y −0.364 at x −0.135 to −0.331 at x 0.244. End plates 0.03 × 1.375 × 0.05 at (−0.145, 0.2925, ±0.315); beams 0.16 × 0.06 × 0.05 at (−0.08, 0.95, ±0.315). The inner edges at |z| 0.29 hold the 0.34 m ball with contact normals 58.5° from vertical (C2's edges at 0.33 held it at 76°), and the ball is 0.10 m wider than the gap.
  - **Material.** Restitution 0, friction 0, rolling resistance 0.035: a dead, slick frame. Measured at the catalogue's friction 0.3 (§6, C3 probe), the guide steered an off-centre ball and slowed it, and the perch turned a ball's leftover spin into a roll back off the rails onto the swing. One material serves the whole frame body, so its posts and feet are slick too. The rolling resistance is the catalogue Ball's: on slick rails only rolling resistance spins a perched ball down, and a Tennis ball brings none of its own. A grippier guide with a slick perch would widen the alignment tolerance (Cargo), but a static frame carries one material; that is deferred to the engine queue ([`#static-frame-per-surface-material`](../../../_bmad-output/implementation-artifacts/deferred-work.md#static-frame-per-surface-material)).
- **Swing (body 1, dynamic).**
  - Two arms down to a fingered cup: three finger strips, each a floor, a back wall and a lip, between two side walls; the interior between the side walls is 0.80 m.
  - Every box is in the adopted design. The fingers interleave in depth with the guide, so the swing never strikes it. C3's perch overlaps the outer fingers' depth band (|z| 0.29–0.34 against 0.19–0.31), so the perch clears the swing by distance instead; the swing turns about the pivot, so each part's distance from it never changes:
    - **Rails:** every rail point lies within 0.44 m of the pivot, and every finger point at least 0.72 m from it (the back walls' top inner corners, √(0.40² + 0.60²)).
    - **End plates:** they stand at x −0.16 to −0.13 from y −0.395 upwards. The fingers pass x ≈ −0.145 only with their floors and lips, at y −0.99 or lower, far below the plates' bottom.
    - **Beams:** at (−0.08, 0.95), their underside at 0.92 m, above the swing's highest point, 0.339 m above the pivot at the 80° stop (§6).
  - Mass 0.2 kg, uniform: the [adopted design](#el-223-adopted-design)'s "Swing (0.2 kg, uniform)", the design probe's input "exactly as recorded", and light against the 1 kg ball it carries. Centre of mass (0.0428, −0.8281, 0). Principal moments 0.03325, 0.04050 and 0.02319 kg·m² in a frame turned 0.0629 rad about z; 0.1607 kg·m² about the pivot.
  - Restitution 0.05, friction 0: a dead, slick cup.
- **Hinge.** `RevoluteTravel.Limited`, −5° to 80°; no spring; friction torque 0.05 N·m; initial angle 0; no drive; the bodies do not collide with each other. The empty swing settles where its centre of mass is under the pivot (−2.96°), within its friction band of ±1.76°.
- **Parameters, ports, stores, signal nodes.** None.
- **Presentation.** The swing body binding (`Visual/Swing`) only.
- **Palette.** Motion, "Passive impact scoop", order 130 ([palette allocation](readiness/palette-allocation.md)). Metadata colour is the Motion cyan.

### Art and solidity

Every visible box is solid. Each mesh has a box collider of its own size and pose on its body (`VisibleSolidColliderTests`, row `passive_impact_scoop`), and there is no decorative or printed part.

| Node | Mesh | Body |
| --- | --- | --- |
| Feet, arms | Navy boxes | Feet on 0; arms on 1 |
| Posts, crossbeam, guide hangers and beams, perch end plates and beams | Cream boxes | 0 |
| Guide plates, perch rails, cup lips | Gold boxes | Plates and rails on 0; lips on 1 |
| Cup side walls, floors and back walls | Cyan (the Motion colour) boxes | 1 |

The colours are those of the approved palette (navy, cream, gold and cyan, as the Impact lever uses them). Icon: a gantry with a hanging cup and a curved arrow up to a ledge. It differs from the Impact lever (a balanced beam) by the hanging cup, and from EL-224 by having no weight.

### Behaviour and numbers

- **Carry.** A ball rolling in over the lip strikes the back walls, and the pair swings up about the pivot.
  - With a slick cup, the cup moves the ball only through its centre, so the ball's rolling spin does not oppose the swing. A 5.5 m/s Basketball gives the pair 11.0 J of orbital energy; a grippy cup that locked the spin would give 6.4 J (§6, design probe).
  - The swing reaches its 80° stop. The guide turns the ball off the cup and carries it alone round the inside of its arc, over the top 0.52 m above entry.
  - The ball drops onto the perch rails and slides down their 5° fall to the end plates, which stop it dead with its centre at (0.047, −0.170).
  - It rests 0.440 m above its entry height, inside the swing-clear limit (x ≤ 0.34), and its spin comes to rest.
  - The empty swing falls back to its friction band.
- **Energy.** No store, drive, spring or counterweight: all the lift is the ball's own arrival. Its arrival of about 5.5 m/s comes from a Ramp run-up dropping 2.83 m.
- **Stall.** At about 3 m/s the ball rises only to the guide's lower wall (0.145 m above entry). At 2 m/s and below it is not lifted at all: the light swing takes its momentum and swings up alone.
  - Every stalled ball leaves through the cup's front, between the deck's end and the tilting lip, and falls through the open floor to the surface below, clear of the swing's sweep.
  - The empty swing returns to its hang and comes to rest there.
- **Wrong entry.** A ball arriving into the back meets the guide's lowest plates and stops dead (frame restitution 0). One arriving into the side stops dead against a post (frame restitution 0) and never touches the swing, which stays at its hang (peak 0°). One arriving 0.5 m off centre in depth knocks the swing aside and rolls past. None is carried.
- **Cargo.** The supported ball is radius 0.340 m: the Basketball, or a Tennis ball at 0.34.
  - A wider ball is not carried. At r 0.425 it strikes the arms (0.79 m apart) and is not lifted.
  - An undersize ball (r 0.27) is lifted 0.61 m but is not held: it loses the guide at its top and drops through the perch's open middle, between the guide and the rails' end, then out through the open floor.
  - **Alignment tolerance: arrivals within ±3 cm of the centre line perch.** At 0.05 m off centre in depth the ball rocks from side to side on the guide's two strips, fails to crest the guide's top and falls back out of the cup's front onto the deck. It comes to rest there in front of the swing's sweep, and the empty swing returns to its hang (§5, P3c).

## 3. Engine capabilities

| Capability | Mark | Symbol | Test |
| --- | --- | --- | --- |
| Limited passive hinge with stops | present | `MechanicalContractValues.cs:149` | `ImpactLeverTests.AngularLimitsBoundary_StopsArrestTravelWithoutPenetration` |
| Impact turning a hinged body | present | `MechanicalContracts.cs:25` | `ImpactLeverTests.AlignedBowlingBallImpact_FlingsPayloadUpward` |
| Hinge friction torque holding and resisting | present | `MechanicalContractValues.cs:158` | `RevoluteHingeFrictionTests.AHingedBarTurnsWithTheTorqueLeftAfterItsFrictionTorque` |
| Moving hinge body's colliders read from the scene | present | `ImpactLeverElementDeclaration.cs:65` | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` |
| A concave compound (cup) on a hinged body carrying a ball through a swing | present | same symbols | `ImpactScoopTests.AFastBallIsCarriedUpOntoThePerch` |
| A hinge moving body whose centre of mass is off the pivot and off its axis, with constant mass and a turned principal frame | present | `WorkshopPhysicsCompiler.cs:21`, `RevoluteRows.cs:67-68`; constant mass with a principal frame as on the Motor and Clutch hinge bodies | `ImpactScoopTests.AnEmptySwingHangsWithItsCentreOfMassUnderThePivot` |
| A named package bound with no S owner in its ledger entry, which states its "(no earlier S owner)" marker | present | `tools/Coverage/NamedPackageSources.cs` (the [coverage-reader change](#el-223-coverage-reader)) | `CurrentCatalogueTests.ANoOwnerLedgerAdmitsABindingWithoutADecision`, `CurrentCatalogueTests.NamedDecisionFollowsTheLedgerOwner` |

Counts: 7 present, 0 untested, 0 narrower, 0 missing. The capability probe re-ran on published main `ff7ccb63`, after ENGINE-ROW-KERNEL. The offset centre of mass was present but untested until this slice; the coverage reader's no-owner admission was missing and is owned by this slice. No engine story is needed.

## 4. Sources and legacy

- **Requirement.** [todo-412](../requirements.md#todo-412): "Arriving ball's momentum rotates a shallow hinged cup and carries the same ball upward before release. No raised counterweight or automatic boost; distinct from the counterweighted launcher above."
- **Campaign.** Chapter 5 (41–50), "passive impact scoop"; coverage row "… passive scoop, counterweighted scoop, …".
- **Legacy.** None.

## 5. Acceptance outline

Rewritten 19 December 2026 and for review round 1 on 20 December 2026; the rows are the slice contract's A1–A10. The rig is card §6's [probe rig](#el-223-probe-rig): the scoop's pivot at world (0, 3, 0), a level 1 m Ramp deck at the lip top, and a run-up of a 12° Ramp of 3 m and two 25° Ramps of 3.8 m.
- **Speed.** Read 0.5 m before the deck's end. Each row first checks that its run-up gave the named arrival (a fixture guard).
- **Rise.** The ball centre's highest point above its entry height after that read.
- **Perched.** At rest (under 0.1 m/s over the last 1 s of the 8 s guard), with its centre at least 0.40 m above entry (24x's floor) and on the rails inside the swing-clear limit (x from −0.13 to 0.34).
- **Clear.** The ball's centre ends farther from the hinge axis, measured in the hinge plane (x, y), than the swing's reach there (1.142 m) plus its own radius, so no swing box can touch it at any angle. The reach is defined in that plane; in 3D some swing corners lie up to about 1.185 m from the pivot, for example (0.45, −1.0, 0.45).
- **In front of the sweep.** The ball's nearest point towards the scoop, its centre x plus its radius, ends below the swing's least x over its hinge range, −0.540 m: the floor's front-bottom corner (−0.45, −1.05) at the −5° stop (§6's swing boxes). No swing box can touch it at any angle.
- **Settled swing.** In its hang band (−4.72° to −1.20°) and turning under 0.02 rad/s over the last 1 s, the §5.3 sleep threshold; a swing still rocking 1° about its hang peaks at 0.056 rad/s.
- **Not lifted.** A rise below 0.2 m, half the floor: a carried ball rises 0.52 over the guide, a refused one under 0.06.
- **Same ball.** The body identity, read at every tick.
- **Supported cargo.** The 0.34 m ball (the Basketball, or a Tennis ball at 0.34) arriving from the front at 5.5 ± 0.2 m/s; arrivals within ±3 cm of the centre line perch (§2).

| Row | Given / When | Then | Control and boundary | Test |
| --- | --- | --- | --- | --- |
| P1 (A1) | A Basketball, and a 1 kg Tennis ball of radius 0.34, each arriving at 5.5 ± 0.2 m/s | The same ball is perched by 8 s with its spin at rest (under 0.1 rad/s), and the empty swing is back below 10° | Control: about 0.8 m/s gains no free lift; its rise stays within its arrival kinetic energy (translational plus rotational, from the read's spin) ÷ (m g) + 0.05 m, 0.097 m, below the perch | `ImpactScoopTests.AFastBallIsCarriedUpOntoThePerch` |
| P2 (A2) | A Basketball arriving at about 3 m/s | Not carried: its rise stays below 0.30 m (a stalled ball reaches the guide's lower wall, 0.145; a carried one the guide's top, 0.52) | Boundary: with P1's 5.5 m/s it brackets the minimum, which is not pinned | `ImpactScoopTests.BelowTheMinimumEnergyTheBallIsNotCarried` |
| P3 (A3) | Arrival into the back, into the side, and 0.5 m off centre in depth, each at 5.5 m/s | Not lifted | Control: P1's centred front arrival is perched | `ImpactScoopTests.WrongSideAndOffCentreEntriesAreNotCarried` |
| P3b (A3b) | A front arrival at 5.5 m/s, 0.03 m off centre in depth, either side: inside the alignment tolerance | Perched | Boundary: P3c | `ImpactScoopTests.ASlightlyOffCentreArrivalIsStillPerched` |
| P3c (A3c) | A front arrival at 5.5 m/s, 0.05 m off centre in depth, either side: beyond the tolerance | Not perched; the ball at rest in front of the sweep; the swing settled; every position finite and no move between ticks over 0.15 m | Boundary row: pins the defined refusal | `ImpactScoopTests.BeyondTheAlignmentToleranceTheBallIsRefusedClearOfTheSweep` |
| P4 (A4) | A Tennis ball of radius 0.425 at 5.5 m/s; one of radius 0.27 | The oversize ball is not lifted. The undersize ball is lifted to the perch height, then falls back below its entry and ends clear | Boundary: the supported radius 0.34 is perched (P1) | `ImpactScoopTests.OnlyTheSupportedBallSizeIsPerched` |
| P5 (A5) | Two Basketballs started 1.5 m apart on the run-up, reaching the deck 0.2 s apart | Both are read under their own identities at every tick, no move between ticks exceeds 0.15 m, every value is finite, the first is perched and the trailing ball ends clear | — | `ImpactScoopTests.TwoBallsInQuickSuccessionStayPhysical` |
| P6 (A6) | A Basketball launched in free flight at the cup at 5.5 m/s with its rolling spin | Ball and swing, one unpaid set, never hold energy above their state before the ball strikes (the shared Island Energy envelope), and the ball is carried onto the perch | Excluded defect: energy created by the carry. Whether a lift was paid is P1's control | `ImpactScoopTests.TheCarryCreatesNoEnergy` |
| P8 (A7) | P1's Basketball: Run, Reset, Run; Save, Load | After Reset the ball is at its start and the swing at its authored 0°. The second Run perches the ball again. Save and load keep the instances, and a save giving the scoop a parameter is refused (`OutOfRange`). | — | `ImpactScoopTests.ResetAndReloadRestoreTheScoop` |
| A8 | An empty scoop, run 2 s | The swing hangs within −4.72° to −1.20° (its centre of mass under the pivot, ± the band of §2's 0.05 N·m friction torque) and is at rest (under 0.02 rad/s over the last 0.5 s) | A centre of mass at the pivot or on its axis would stay at 0° | `ImpactScoopTests.AnEmptySwingHangsWithItsCentreOfMassUnderThePivot` |
| A9 | A Basketball arriving at about 0.8, 2 and 3 m/s | The ball ends clear of the swing, and the swing settles at its hang | Defect excluded: C2's stalled ball left under the swing, which rested on it | `ImpactScoopTests.AStalledBallLeavesTheSweepAndTheSwingReturnsToItsHang` |
| A10 | P1's Basketball | The swing's greatest angle is 80 ± 0.5° and its least −5 ± 0.5° | A stop removed or moved a degree fails | `ImpactScoopTests.TheHingeStopsBoundTheSwing` |

No ports, so wrong-kind connection refusal does not apply. P7, the requirement's run-up → scoop → elevated Pipe → cushion continuation, moved to [EL-215](EL-215-damped-cushion.md) under OD8: its A8 runs the run-up onto this part's perch and on from there.

**Integration.** Ramp (the rig), the Basketball and the Tennis ball (delivered); EL-215 cushion (later). Coverage binding: the "Package source binding" section below, which has no Decision line because the ledger names no S owner. It is admitted by the slice's [coverage-reader change](#el-223-coverage-reader). A level that places it also needs S8.

**Delivery.** One element slice at its place in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers).
- **Files.**
  - `elements/PassiveImpactScoop/`: project, declaration and `.uid`, `passive_impact_scoop.tscn`, icon and import.
  - `CuriousContraptions.tests/ImpactScoopTests.cs`.
  - The package's Specs row in `CuriousContraptions.tests/VisibleSolidColliderTests.cs`.
  - Two shared guards that read every package:
    - the compound branch of `PackageRuntimeParityTests.EveryDerivedCompiledLaneIsItsF32ClosedForm`. The swing's compiled inertia and declared centre of mass must match the uniform-density sum of its own boxes.
    - the reviewed qualified name `ContactWorkEffect.Passive` in the solver-name scan of `WorkshopPhysicsLawTests`, because the Id adds the catalogue word "passive". The registration filter of `docs/delivery-workflow.md` now selects that class, which round 1 showed a new package Id can trip.
  - `tools/Coverage/NamedPackageSources.cs`, with its tests in `tools/Coverage.Tests/CurrentCatalogueTests.cs`.
  - The one `CuriousContraptions.slnx` project line. There is no explicit test-project `Compile` line, since every top-level test source compiles by one rule (completion-ledger DC-85, owned by this slice, in [the ledger](readiness/completion-ledger.md)).
- **Review tier.** Engine: the coverage tool change, and the first Run of an offset hinge centre of mass.
- **Disqualified if** a carried ball tunnels through the cup or the guide, sticks in the cup, or fails to reach the perch at 5.5 m/s. The outcome rows above do not change.

## 6. Open questions

1. *Release angle as a parameter?* Resolved: fixed. Hinge limits are constants in the declaration (`MechanicalContractValues.cs:153`), and D13 fixes size per kind.
2. *Exact minimum approach speed.* Resolved: not pinned. P1's arrival is about 5.5 m/s (24x), which the design probe of 19 December 2026 showed perches the ball; 3 m/s stalls (§5 P2).

### Planning answers of 30 November 2026 (owner decision 24t)

The slice planned on 30 November 2026 against published main `0c95d0a5`, before ENGINE-ROW-KERNEL. These answers stand. The slice re-planned from published main `ff7ccb63` after ENGINE-ROW-KERNEL published, and re-ran its design probe there on 19 December 2026, since the kernel changed every contact and hinge row the probe measured.
- **OD1 and OD5 (owner): probe first.** The release design is settled by a design probe on the production engine before the contract is fixed, not by tuning after it.
- **OD2 (owner): entry under 24t**; its place is in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (owner decision 24w).
- **OD3 (owner): no prerequisite slice** other than the engine it runs on.
- **OD4 (owner): the corrected numbers.** §2's energy figures are re-derived from the declared geometry (the capture ratio, the arrival speed and the rise); the cargo numbers are superseded by the cargo answer below.
- **OD7 (owner, not invoked): the probe's fallback.** Had three derived design candidates all failed, the owner would have chosen between catch-and-return and a redefined mechanism, with no fourth candidate and no tuning; the first candidate (OD6) passed, so OD7 was not invoked. Its rule carried into the first planning step's design probe (candidates C1 and C2 below).
- **OD8 (owner): the perch is the release.** The carried ball leaves the cup onto a fixed perch on the frame above its entry height, not by tipping out of the raised cup into a Receiver; the run-up → scoop → elevated Pipe → cushion continuation belongs to [EL-215](EL-215-damped-cushion.md).
- **Cargo (owner, "Probe for all presets first").** A fixed perch for every preset (radius 0.20–0.425 m) fails its necessary conditions at the 30 November probe's arrival of about 7 m/s (superseded by owner decision 24x's 5.5 m/s, at which the first planning step's design probe checks the narrowed cargo), so the supported cargo is narrowed to the Basketball size, radius 0.340 m (the Basketball, or a Tennis ball at 0.34).
- **OD6 (coordinator): the design probe.** The probe adopted a frame-mounted curved guide that turns the ball off the cup near a hinge angle of 70° onto two fixed perch rails, with the cup built of fingers that interleave in depth with the guide and perch so the frame and the swing never collide; a plain cup rode the ball back down. <a id="el-223-adopted-design"></a>The adopted design (candidate C1), the input to the [first planning step](#el-223-first-planning-step), in the scoop frame (origin at the pivot, metres, y up, z across the cup's depth):
  - **Depth bands** (the C1 and C2 layout, superseded for the perch: C3 moved it into the outer fingers' band and clears it by distance, §2). Swing fingers (floor, back wall and lip) at |z| ≤ 0.07 and 0.19–0.31; swing side walls at |z| 0.40–0.45 and arms at 0.395–0.455; the static guide at |z| 0.09–0.17, the static perch at 0.33–0.38 and the frame's posts at 0.475–0.625. Every gap between bands is at least 0.015 m (0.02 m, except 0.015 m between the perch and the arms), so no guide, perch or post box shares a depth with a swing box at any hinge angle. The frame's base and crossbeam span every band and clear the swing by position instead: every swing point lies within 1.142 m of the hinge axis in the hinge plane (the floor's outer corners, √(0.45² + 1.05²)), under the base top's 1.30 m below the pivot, and at the 80° stop the swing's highest point is 0.9848 × 0.45 − 0.1736 × 0.6 = 0.339 m above the pivot (the side walls' and back wall's top outer corners), under the crossbeam's underside at 0.92 m.
  - **Swing (0.2 kg, uniform).** Arms 0.06 × 0.6 × 0.06 at (0, −0.3, ±0.425); side walls 0.9 × 0.4 × 0.05 at (0, −0.8, ±0.425); in each finger strip (z = 0, 0.14 wide; z = ±0.25, 0.12 wide) a floor 0.9 × 0.05 at y −1.025, a back wall 0.05 × 0.4 at (0.425, −0.8) and a lip 0.05 × 0.05 at (−0.425, −0.975). Centre of mass (0.0428, −0.8281, 0); principal moments 0.0332, 0.0405 and 0.0232 kg·m² in a frame turned 0.0629 rad about z; 0.1607 kg·m² about the pivot. Hinge −5° to 80°, friction torque 0.05 N·m; restitution 0.05, friction 0.5 (C1's material: C2 and C3 set the swing's friction to 0, §2). The interior between the side walls is 0.80 m.
  - **Frame (static).** Restitution 0, friction 0.05 (C1's material: C2 set friction 0, and C3 added rolling resistance 0.035, §2). Base 0.9 × 0.1 × 1.3 at (−0.25, −1.35, 0) (C3 replaced it with two feet, §2); posts 0.15 × 2.28 × 0.15 at (0, −0.16, ±0.55); crossbeam 0.15 × 0.06 × 1.25 at (0, 0.95, 0).
  - **Guide (z = ±0.13, 0.08 thick).** Ten plates 0.14 × 0.03, plate k (k = 0 to 9) tangent at its middle angle φ = 56.5° + 13°·k to the circle of radius 0.528 about (0.34472, −0.28925), its centre at that point plus 0.543·(sin φ, −cos φ) and turned φ about z; a hanger 0.03 × 0.68 at (0.405, 0.61) and a beam 0.42 × 0.06 at (0.21, 0.95).
  - **Perch (z = ±0.355, 0.05 thick; C1 and C2, replaced by C3's narrower, sloped perch, §2).** Rails 0.55 × 0.03 at (0.145, −0.265), spanning x −0.13 to 0.42 with their top at y −0.25; end plates 0.03 × 1.26 at (−0.145, 0.35); beams 0.16 × 0.06 at (−0.08, 0.95).
  - **Rest height (C1 and C2).** A ball of radius r on the rails (contact at |z| = 0.33) rests with its centre at y = −0.25 + √(r² − 0.33²); for r = 0.340 that is −0.25 + 0.082 = −0.168, and with the entry centre at −0.61 (the deck top −0.95 plus the 0.34 m sphere) the perch height is 0.442 m above entry. A perched ball is clear of the returning swing while its centre is within 0.38 m of the pivot (the back-wall tops at radius 0.72 less 0.34), which on the rails is x ≤ 0.34. C3's rails rest it at (0.047, −0.170), 0.440 above entry.
  - <a id="el-223-probe-rig"></a>**Probe rig (30 November 2026).** The scoop is placed with its pivot at world (0, 3, 0). The approach deck is one delivered Ramp part (width 1.3 m) laid level, 1.0 m long, its top at the lip top, pivot-frame y −0.95, spanning pivot-frame x −1.56 to −0.56, so it ends 0.56 m in front of the pivot, clear of the swing's front corner at −5°. The run-up is further Ramp parts (width 1.3 m) rising from the deck's far end away from the scoop, each extended 0.05 m past its joints so the joints are seamless: one 12° segment of up to 3 m, then 25° segments of at most 3.8 m each, their total drop above the deck setting the arrival speed. The Basketball rolls on its 0.34 m sphere, its only solid (its seam is printed, owner ruling of 16 December 2026), so its entry centre is pivot-frame y −0.61 (world 2.39). The deck speed is read 0.5 m before the deck's end.
  - **Measured, on the pre-kernel engine at published main `0c95d0a5`:** a Basketball arriving at 7.30 m/s (a Ramp run-up dropping 5.0 m) came to rest at x 0.169, 0.431 m above its entry centre (measured with the former seam torus, entry centre −0.60; EL-223's slice re-measures it on the sphere-only ball), with the empty cup back at −4.2°; a Tennis ball of radius 0.34 m and 1 kg arriving at 7.26 m/s rested 0.431 m above entry; one arriving at 6.53 m/s (a 4.0 m drop) also perched; a ball arriving at 2.43 m/s rode back to the deck; radius 0.345 clipped the rails' far end. No run at about 5.5 m/s was made.
- **OD9 (coordinator, game intent).** An undersize ball, outside the supported band, may fall between the perch rails and prop the returning cup: plain physics of a Basketball-only part, not a defect. *C3: the open floor rules the prop out. An undersize ball drops through the perch's open middle and out through the open floor (§2, A4).*
- <a id="el-223-design-probe-result"></a>**Design probe of 19 December 2026 (first planning step, published main `ff7ccb63`, sphere-only Basketball).** Each step's rig, pass conditions and predictions were declared before its run; the [slice contract](../../../_bmad-output/implementation-artifacts/spec-el-223-passive-impact-scoop.md) carries the evidence.
  - **C1, as recorded above: failed inside the band.**
    - The Basketball read 5.564 m/s on the deck. The pair swung to the 80° stop, but the ball came to rest against the guide's near-vertical lower wall, 0.34 m above entry.
    - Ball and cup then fell back together. The ball dropped out of the cup onto the frame base, and the cup came to rest on it at 36.6°.
    - The Tennis ball's run (5.865 m/s) was outside the band, a fixture fault.
    - The arithmetic: the grippy cup locks the ball's opposing spin, so capture keeps 6.43 J against the 6.38 J needed to cross the guide top. That leaves about 0.05 J for the 1.55 J the guide transition was measured to cost.
  - **C2: C1's geometry, mass and hinge, with friction 0 on the cup and on the frame.** Derived on paper under the escalation rule and passed at its one probe.
    - A slick cup moves the ball only through its centre, so the spin does not couple and capture keeps the orbit's 10.98 J. A slick frame removes the guide's friction loss, and stops a perched ball's spin rolling it back towards the swing.
    - Basketball (2.83 m drop, 5.564 m/s) and Tennis ball (1 kg, r 0.34, 2.49 m drop, 5.536 m/s): both perched.
    - Rest point: x −0.049 and y −0.169, 0.441 m above entry, with speed 0.0000 over the last 1 s.
    - Empty swing back at −4.44°. Hinge range [−5.00°, 80.00°]. Largest move between ticks 0.047 m. Every value finite.
    - Every pass condition held; the rails' rest height for the sphere-only ball is 0.442, not the 0.43 of the pass condition's wording. C2 was adopted until review round 1 replaced it with C3 (below), which §2 states.
  - **Offset centre of mass.** Before arrival the empty swing hung at −2.39°, inside its derived band of −4.72° to −1.20°. A centre of mass at the pivot would have stayed at 0°.
  - The probe file was deleted; its rig is the fixture of `ImpactScoopTests`.
- <a id="el-223-c3"></a>**Candidate C3, review round 1 (20 December 2026).** Coordinator rulings on the first candidate: a ball that stalls must leave the swing's sweep; the perch must hold the ball securely, including arrivals 0.03 and 0.05 m off centre; frame friction 0.3 unless that fails the carry or perch.
  - C3 opens the floor (two feet) and narrows the perch to inner edges at |z| 0.29, sloped 5° towards the end plates (§2). Every stalled ball (0.8, 1.9 and 2.9 m/s) fell through to the workbench, and the empty swing settled at −4.44°.
  - At friction 0.3 the centred carry jammed: leftover spin rolled the perched ball back off the rails onto the swing. The frame stays slick, with rolling resistance 0.035 so a Tennis ball's spin also comes to rest.
  - Raising and shortening the rails cleared an off-centre ball's entry but lost the ±0.03 rows (the ball struck the rails' high corner from the side), so §2 keeps the lower rails. The ±0.05 ball fails to crest the guide's top: it rocks on the guide's two strips and turns back at x 0.378, short of the top at 0.345, so no perch can catch it. The centred carry holds across the deck band (5.28 and 5.70 m/s both perch). The coordinator's ruling of the same day set the alignment tolerance at ±0.03 m and turned the ±0.05 rows into the P3c boundary row; separate guide and perch materials are deferred ([`#static-frame-per-surface-material`](../../../_bmad-output/implementation-artifacts/deferred-work.md#static-frame-per-surface-material)).
  - Run log: [review round 1 repair](../../../_bmad-output/implementation-artifacts/run-logs/spec-el-223-passive-impact-scoop.md).

<a id="el-223-first-planning-step"></a>
### First planning step: rewrite sections 2 and 5 (coordinator ruling, 7 December 2026)

- **Owner.** EL-223's slice (`named-el-223`); its planning starts with this step.
- **Gate.** Sections 2 and 5, with §3's capability rows and §1's Status and Related rows, are rewritten from the inputs below and pass the slice's planning [Scoped Pass](../../../_bmad/custom/bmad-loop-protocol.md#capability-probe) before any implementation.
- **Inputs.**
  - The owner's OD8 (the perch is the release) and cargo answer (Basketball size, radius 0.340 m) above.
  - [Owner decision 24x](readiness/owner-decisions-2026-11-22.md) (7 December 2026, "Lower floor to what physics gives"): this step sets P1's lift floor and the perch height from the adopted design, at about 0.4 m above entry, keeping P1's arrival of about 5.5 m/s. The lift floor is decided; this step does not ask the owner about it.
  - The [adopted design](#el-223-adopted-design) (OD6, above), its probe rig, its geometry and its measurement.
  - The other answers above, and the arithmetic below, which shows why the plain cup of the current sections cannot stand.
- **P4.** The cargo answer fixes P4's supported ball: radius 0.340 m enters and is perched. The oversize refusal follows from the rewritten geometry (a ball wider than the 0.80 m interior does not enter) and the undersize row from OD9; this step derives both, and only a change to the supported cargo goes to the owner.
- <a id="el-223-design-probe"></a>**Design probe.** Run once, on published main after ENGINE-ROW-KERNEL, before §2 and §5 are fixed:
  - *Where.* A probe-only test file in the slice's working tree, outside the candidate and deleted before it, as the 30 November probe was; no production code changes for it.
  - *Inputs.* The [adopted design](#el-223-adopted-design) and its [probe rig](#el-223-probe-rig) exactly as recorded; a Basketball (1 kg solid sphere, radius 0.340 m) on that rig, the run-up's drop chosen and recorded before the run so that the deck speed is 5.5 ± 0.2 m/s (about 2.8 m, from the 30 November rig's v ≈ 3.27 √h, h the drop in metres), a fixture-validity condition checked first (the band keeps the probe's arrival inside the run-ups a player builds for P1's 5.5 m/s; failure guarded: a probe passed or failed at an arrival outside that band); the same run repeated with a Tennis ball of radius 0.34 m and 1 kg.
  - *Pass condition, declared before the run, one run per ball, no tuning.* Each of the two runs, the Basketball's and the Tennis ball's, checks its deck band and every condition below for its own ball; failure of either run is a probe failure. Over an 8 s guard at 120 Hz, from committed reads: the same body throughout, no move above 0.15 m between ticks and every value finite; at 8 s the ball's centre at perch height (within 0.02 m of the rails' rest height, 0.43 m above entry) and so at least 24x's floor of about 0.4 m above its entry, its speed under 0.1 m/s over the last 1 s and its centre over the rails inside the swing-clear limit (x ≤ 0.34 m); the empty swing back below 10°; and no swing box ever reaching a frame, guide or perch box (failure guarded: the swing striking the frame), checked as the hinge angle staying inside ±146° at every tick: the guide, perch and post boxes lie in other depth bands, the base clears the swing at every hinge angle, and a swing box first reaches the crossbeam (x within ±0.075 m, y 0.92–0.98 m) at about 146.2° either way (147° at whole degrees). Failure of any one is a probe failure.
  - *Records.* The deck speed, the rest position and rise, the end hinge angle and each condition's value, written into §6 beside the adopted design and into the slice's contract; the probe file is then deleted.
  - *Escalation.* A failure with the deck speed inside 5.5 ± 0.2 m/s is not tuned (a run outside the band is a fixture fault, re-run with a corrected drop): under OD7's rule the planner may derive up to two further candidates on paper, each probed once the same way, and if none passes the step stops and reports the measurements to the owner (24x's floor and arrival are not changed here).
- **Escalation.** Any acceptance change beyond OD8, the cargo answer and 24x is player-visible and goes to the owner from this step. If the [design probe](#el-223-design-probe) cannot perch a Basketball arriving at 5.5 ± 0.2 m/s (its deck band) at about 0.4 m above entry, the step stops and reports the measurement to the owner, as the probe's escalation states; it does not change 24x's values itself.
- <a id="el-223-coverage-reader"></a>**Coverage-reader change (this slice's).** The coverage reader (`tools/Coverage/NamedPackageSources.cs`) admits a named package only from an `EL-*.md` spec whose binding names an `EL-NNN` identity, a `todo-N` acceptance co-anchored with a `sequence-task-N` (the ledger entry holding that one todo link, and the todo anchor immediately followed by the task anchor in `requirements.md`) and a `**Decision:**` matching the one S owner in the ledger entry. EL-223's ledger entry names no S owner, so EL-223's slice owns one bounded change to it, and no other: a binding's `**Decision:**` line follows the ledger's S owner, so a ledger entry with no S owner and no `**Decision:**` line is admitted with no decision reference, and a `**Decision:**` line present while the ledger names no S owner, or absent while it names one, is refused with a typed reason. Its tests go red, then green, before this spec's Package source binding section is added; an identity whose todo is not co-anchored with a sequence task (a scope-index todo shared by several identities) is still refused, and the reader's other widenings stay with the coverage follow-on story S7. Every identity whose ledger todo is a scope index shared by several identities (for example `todo-199`) is admitted neither by this change nor by S7 but by its own slice (coordinator ruling, 8 December 2026, for six such identities; for every such identity, coordinator decision 19 December 2026 under owner delegation), as the S7 contract's Excluded list gives them: each such slice first repairs its own source documents, its spec's planned Acceptance row and any wait on S7 for its own admission included, and then binds through the identity's own requirement anchor (`element-NNN`), co-anchored with its sequence task, as the acceptance lead. An identity that also needs one of S7's admissions (a declared companion package, as EL-078, EL-084 and EL-088 do) still waits for S7 for that admission. <a id="own-anchor-reader-case"></a>The reader case that takes an own anchor as the acceptance lead has one owner: the first slice in the current programme that binds a package through an own anchor, an element slice under this rule or S7 (TH-25's `thermal-25`), adds it as a validator case, and every later slice builds on that published case. Every other document that needs this rule links here.

*History (7 December 2026, before the rewrite).* Sections 2 and 5 then stated the plain cup that tips its ball into a Receiver. No geometry inside the part's footprint released a ball with that cup:
- **Lift.** §2's geometry puts the Basketball's centre d = 0.975 − 0.34 = 0.635 m below the pivot; the swing is 0.2 kg with its centre of mass 0.9 m below the pivot and 0.17 kg·m² about it. The Basketball is a 1 kg solid sphere of radius 0.34 m, I = 0.04624 kg·m², rolling at P1's 5.5 m/s, so its spin opposes the swing: angular momentum about the pivot L = 1 × 5.5 × 0.635 − 0.04624 × 5.5 ÷ 0.34 = 3.49 − 0.75 = 2.74 kg·m²/s. Carried in the cup, I_tot = 0.17 + 0.635² + 0.046 = 0.619 kg·m², so ω = 4.43 rad/s and the pair keeps 6.08 J of the arrival's 21.2 J. Raising ball and swing to hinge angle θ costs (1 × 0.635 + 0.2 × 0.9) × 9.81 × (1 − cos θ) = 8.00 (1 − cos θ) J, so the pair stops near θ = 76°, short of the 80° stop, the ball's centre 0.635 × (1 − cos 76°) = 0.48 m above entry. The stale P1's 0.6 m floor, which 24x replaces, would need 1 − cos θ ≥ 0.945 (θ ≥ 87°), 7.56 J after capture, about 6.1 m/s on arrival.
- **Release.** Near the top the swing falls back at α = 0.2 × 9.81 × 0.9 × sin θ ÷ 0.17 ≈ 10.4 rad/s², 6.6 m/s² at the ball's radius, while the ball rolls along the tilted cup floor at (5/7) g sin θ ≈ 7.0 m/s², gaining about 0.4 m/s² on the cup over a floor it must cross by about 0.6 m: the cup and ball fall back together, as the planning probe observed. A passive cup on a unilateral stop does not tip its ball out at any stop angle; a release needs a fixed part that takes the ball, which is OD8's perch.
- **Width.** The cup's 0.9 m depth less its two 0.05 m side walls leaves a 0.80 m interior, against P4's entering 0.8 m ball and §2's 0.85 m cargo; the posts' inner faces at z = ±0.475 m leave a 0.95 m gap, which bounds the cup's outside width (0.9 m), not its interior.
- **Also supplied by the rewrite.** §2 gives the swing one moment (0.17 kg·m² about the pivot) where admission needs all three principal moments about its centre of mass; P5's "not moved without contact" has no observable; P1 places no Receiver relative to the raised cup, and P7 moved to EL-215 under OD8.

Needs the owner: only an acceptance change beyond OD8, the cargo answer and 24x, or the escalation above, raised from this step.

## Package source binding

**Package:** passive_impact_scoop.
**Named identity:** [EL-223](../invest/named-elements.md#element-223).
**Acceptance:** [todo-412](../requirements.md#todo-412), [sequence-task-377](../requirements.md#sequence-task-377).
**Mode records:** Configuration=Fixed.

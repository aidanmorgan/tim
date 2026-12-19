# EL-223 · Passive impact scoop — named-identity spec

> **Order: its place in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (owner decision 24w).** Its 30 November 2026 planning answers and owner decision 24x are in §6. Sections 2 and 5 predate them and are stale: the slice's [first planning step](#el-223-first-planning-step) rewrites them before any implementation. Audit finding F8 on this draft (in the [batch summary](readiness/new-identities.md), under "For other sessions") is applied in sections 2 and 5.

**Current delivery (7 December 2026):** [EL-223 ledger entry](../invest/named-elements.md#element-223), ledgered 21 November 2026; no earlier spec and no legacy to harvest. Code is cited as `path:line` at published main `76bb6242`; abstraction files are cited by file name and live under `CuriousContraptions.Abstractions*/`. Values are f32; **proposed** values are starting values ([D1](../invest/delivery-batches.md#3-family-level-decisions)). Tests are native; browser qualification is pending.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-223 · Passive impact scoop · Mechanical |
| Requirement anchor | [todo-412](../requirements.md#todo-412) (`sequence-task-377`) |
| Ledger entry / owner | [element-223](../invest/named-elements.md#element-223); slice `named-el-223`, no earlier S owner |
| Disposition | **To deliver as a single element.** Not a family with EL-224: that part has a rope port, a latch and a trigger. Not a duplicate of the Impact lever: here the arriving ball is the one carried. |
| Planned package | id `passive_impact_scoop`, directory `elements/PassiveImpactScoop/` |
| Related | [CAT-034 Impact lever](CAT-034-impact_lever.md) (shape), [EL-224 Counterweighted scoop catapult](EL-224-counterweighted-scoop-catapult.md), [EL-215 Damped cushion](EL-215-damped-cushion.md) |
| Status | Not started. Order: the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (owner decision 24w); its planning starts by rewriting sections 2 and 5 ([first planning step](#el-223-first-planning-step)) |

## 2. Declaration

> **Stale until rewritten.** This section predates the owner's 30 November answers (§6); the slice's [first planning step](#el-223-first-planning-step) rewrites it. Do not implement from it.

Follows `elements/ImpactLever/ImpactLeverElementDeclaration.cs:12`: a static frame carrying one passive limited hinge.

- **Interfaces.** `IHingeElement` (`MechanicalContracts.cs:20`), `ISceneGeometryElement` (`SceneGeometry.cs:10`).
- **Frame (body 0, static).** Base 1.4 × 0.1 × 1.3 m and two posts 0.15 × 1.5 × 0.15 m at z = ±0.55 m carrying the pivot 1.4 m above the base. The swing passes between the posts. Restitution 0, friction 0.3.
- **Swing (body 1, dynamic).** Two arms 0.06 × 1.0 × 0.06 m from the pivot down to a shallow cup: floor 0.9 × 0.05 × 0.9 m, back wall 0.05 × 0.4 × 0.9 m, two side walls 0.9 × 0.4 × 0.05 m, a 0.05 m lip across the open front. Pivot to cup centre 1.0 m. At rest the cup floor is 0.4 m above the base, so a lesson supplies an approach deck (a ledge or a Ramp's end) at that height. Mass 0.2 kg, centre of mass 0.9 m below the pivot, inertia about the pivot 0.17 kg·m² (declared as principal moments about the centre of mass). Restitution 0.05, friction 0.5: a dead, grippy cup.
- **Hinge.** `RevoluteTravel.Limited`, −0.087 to 1.4 rad (−5° to 80°); no spring; friction torque 0.05 N·m; initial angle 0; no drive.
- **Parameters, ports, stores, signal nodes.** None.
- **Presentation.** Swing body binding only.
- **Palette.** Motion, "Passive impact scoop", order 130 ([palette allocation](readiness/palette-allocation.md)).

### Art and solidity

| Node | Mesh | Class |
| --- | --- | --- |
| Base and posts | Boxes, cream `#e8dccb` | Solid, colliders on body 0 |
| Arms | Boxes, navy `#1c2836` | Solid, colliders on body 1 |
| Cup floor, back, sides, lip | Boxes, sky blue `#7ebcd4`, gold lip | Solid, colliders on body 1 |
| Pivot caps | Discs flush on the posts | Decorative: printed flat |

Icon: a hanging cup on two arms with a curved up-arrow. It differs from the Impact lever (a balanced beam) by the hanging cup, and from EL-224 by having no weight.

### Behaviour and numbers

- A ball rolling in through the open front strikes the back wall and stays in the cup; the pair swings up about the pivot. Near the top of the swing the cup's open front faces down and the ball rolls out over the lip, about 0.8 m above where it entered. A mouth placed under the raised cup receives it. The empty swing falls back under gravity.
- No store, no drive, no counterweight: all the lift is the ball's own kinetic energy. For a 1 kg Basketball the capture keeps about 0.83 of its speed (ball 1 kg against 0.2 kg at the same radius); lifting 0.83 m needs 4.0 m/s after capture, so about **4.9 m/s on arrival**, the speed a ball rolling without slipping gains from a 1.7 m drop (v² = 10/7 × g × h, so h = 0.7 × 4.9² ÷ 9.81 = 1.71 m; 1.2 m is the figure for a sliding body). Below that the swing stalls and the ball rolls back out at the bottom.
- A ball wider than 0.85 m does not enter. A ball arriving from the back or the side meets a wall and is not carried.
- Supported cargo: one ball of 0.4–0.85 m; this covers every preset.

## 3. Engine capabilities

| Capability | Mark | Symbol | Test |
| --- | --- | --- | --- |
| Limited passive hinge with stops | present | `MechanicalContractValues.cs:149` | `ImpactLeverTests.AngularLimitsBoundary_StopsArrestTravelWithoutPenetration` |
| Impact turning a hinged body | present | `MechanicalContracts.cs:20` | `ImpactLeverTests.AlignedBowlingBallImpact_FlingsPayloadUpward` |
| Hinge friction torque holding and resisting | present | `MechanicalContractValues.cs:158` | `RevoluteHingeFrictionTests.AHingedBarTurnsWithTheTorqueLeftAfterItsFrictionTorque` |
| Moving hinge body's colliders read from the scene | present | `ImpactLeverElementDeclaration.cs:65` | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` |
| A concave compound (cup) on a hinged body carrying a ball through a swing | present, untested | same symbols | none; the slice adds `ImpactScoopTests.AFastBallIsCarriedUpAndReleased` |

Counts: 4 present, 1 untested, 0 narrower, 0 missing. No engine story beyond ENGINE-ROW-KERNEL is needed (owner decision 24w; the ledger marks this identity "present"); the slice's planning re-runs the capability probe on published main after ENGINE-ROW-KERNEL.

## 4. Sources and legacy

- **Requirement.** [todo-412](../requirements.md#todo-412): "Arriving ball's momentum rotates a shallow hinged cup and carries the same ball upward before release. No raised counterweight or automatic boost; distinct from the counterweighted launcher above."
- **Campaign.** Chapter 5 (41–50), "passive impact scoop"; coverage row "… passive scoop, counterweighted scoop, …".
- **Legacy.** None.

## 5. Acceptance outline

> **Stale until rewritten.** The tolerances line, the rows below, the Integration paragraph (except its coverage-binding sentences, which are current) and the Delivery paragraph's *Disqualified if* clause predate the owner's 30 November answers (§6); the slice's [first planning step](#el-223-first-planning-step) rewrites them. Do not implement from them. The Delivery paragraph's shape, prerequisites, files and review tier are current.

Tolerances: heights ±0.05 m (the release height is asserted as a floor of 0.6 m above entry, against 0.8 m expected); speeds set by the release height of a Ramp, not asserted; "same ball" is the body identity, exact; stall guard 15 s.

| Row | Given / When | Then | Control and boundary | Planned test |
| --- | --- | --- | --- | --- |
| P1 | Basketball arriving at about 5.5 m/s from a Ramp run-up | The same ball rises at least 0.6 m above its entry height and is captured by a Receiver set under the raised cup | Control: no run-up (1 m/s), it is not lifted | `ImpactScoopTests.AFastBallIsCarriedUpAndReleased` |
| P2 | Arrival at about 3 m/s | The swing stalls below 60° and the ball leaves at the bottom (capture keeps 0.83 of the speed, about 2.5 m/s, a rise of 2.5² ÷ (2 × 9.81) = 0.32 m, which on the 1.0 m arm is acos(1 − 0.32) = 47°) | Boundary: the pair 3 m/s and 5.5 m/s brackets the minimum; the minimum itself is not pinned | `ImpactScoopTests.BelowTheMinimumEnergyTheSwingStalls` |
| P3 | Arrival from the back, from the side, and 0.5 m off centre in depth | The ball is not carried | Control: centred front arrival | `ImpactScoopTests.WrongSideAndOffCentreEntriesAreNotCarried` |
| P4 | A 0.9 m ball (Tennis ball with `radius` 0.45) | It does not enter | Boundary: a 0.8 m ball enters | `ImpactScoopTests.AnOversizeBallDoesNotEnter` |
| P5 | Two balls arriving 0.2 s apart | The first is carried; the second is not duplicated, deleted or moved without contact | — | `ImpactScoopTests.SimultaneousArrivalsStayPhysical` |
| P6 | Any run | The ball's position changes by less than 0.15 m between consecutive ticks (no teleport between mouths) and its height gain never exceeds its arrival kinetic energy ÷ (m g) + 0.05 m, the kinetic energy being translational plus rotational | — | `ImpactScoopTests.TheLiftIsPaidByTheArrival` |
| P7 | Ramp → scoop → elevated Pipe → Trampoline | The ball reaches the pipe's far end | Control: scoop removed | `ImpactScoopTests.ARunUpFeedsAnElevatedPipe` |
| P8 | Run, Reset; Save, Load | Swing at rest angle; second Run repeats P1 | — | `ImpactScoopTests.ResetAndReloadRestoreTheSwing` |

No ports, so wrong-kind connection refusal does not apply; no parameters, so a forged parameter in a save is refused (asserted in P8). P7, the requirement's run-up → scoop → elevated Pipe → cushion continuation, moved to [EL-215](EL-215-damped-cushion.md) under OD8 (its A8, which runs the run-up onto this part's perch and on from there); the §5 rewrite drops it here.

**Integration.** Ramp, Pipe, Receiver, Trampoline (delivered); EL-215 cushion (later). Coverage binding: as the delivered Baseball does it on published main (`tools/Coverage/NamedPackageSources.cs`), the delivering slice adds a "Package source binding" section to this spec (Package `passive_impact_scoop`; Named identity EL-223; Acceptance todo-412 and sequence-task-377; no Decision line, since the ledger names no S owner; Mode records `Configuration=Fixed`). It is not added now, because the reader parses every EL spec that carries that heading; the slice first makes the [coverage-reader change](#el-223-coverage-reader) it owns. A level that places it also needs S8.

**Delivery.** One element slice at its place in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers). Prerequisites: ENGINE-ROW-KERNEL published; the slice's [first planning step](#el-223-first-planning-step), which rewrites sections 2 and 5; the [coverage-reader change](#el-223-coverage-reader), inside the slice. Files: `elements/PassiveImpactScoop/` (project, declaration and `.uid`, `passive_impact_scoop.tscn`, icon and import), `CuriousContraptions.tests/ImpactScoopTests.cs`, the package's Specs row in `CuriousContraptions.tests/VisibleSolidColliderTests.cs`, `tools/Coverage/NamedPackageSources.cs` with its tests, and the one `CuriousContraptions.slnx` project line; no explicit test-project `Compile` line, since every top-level test source compiles by one rule (completion-ledger DC-85, owned by this slice, in [the ledger](readiness/completion-ledger.md)). Review tier: engine (one untested capability). **Disqualified if** the ball tunnels through or sticks in the cup during the swing, or cannot leave it at the top; the cup's wall heights and the 80° stop are the tuning values, and the outcome rows above do not change.

## 6. Open questions

1. *Release angle as a parameter?* Resolved: fixed. Hinge limits are constants in the declaration (`MechanicalContractValues.cs:153`), and D13 fixes size per kind.
2. *Exact minimum approach speed.* Stale: superseded by the cargo answer, OD6 and owner decision 24x below; P1's arrival is about 5.5 m/s (24x), and the first planning step's design probe measures whether that perches the ball.

### Planning answers of 30 November 2026 (owner decision 24t)

The slice planned on 30 November 2026 against published main `0c95d0a5`, before ENGINE-ROW-KERNEL. These answers stand; the slice re-plans from published main after ENGINE-ROW-KERNEL publishes and re-runs its design probe there, since the kernel changes every contact and hinge row the probe measured.
- **OD1 and OD5 (owner): probe first.** The release design is settled by a design probe on the production engine before the contract is fixed, not by tuning after it.
- **OD2 (owner): entry under 24t**; its place is in the [current programme](../invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (owner decision 24w).
- **OD3 (owner): no prerequisite slice** other than the engine it runs on.
- **OD4 (owner): the corrected numbers.** §2's energy figures are re-derived from the declared geometry (the capture ratio, the arrival speed and the rise); the cargo numbers are superseded by the cargo answer below.
- **OD7 (owner, not invoked): the probe's fallback.** Had three derived design candidates all failed, the owner would have chosen between catch-and-return and a redefined mechanism, with no fourth candidate and no tuning; the first candidate (OD6) passed, so OD7 was not invoked. Its rule carries into the first planning step's design probe.
- **OD8 (owner): the perch is the release.** The carried ball leaves the cup onto a fixed perch on the frame above its entry height, not by tipping out of the raised cup into a Receiver; the run-up → scoop → elevated Pipe → cushion continuation belongs to [EL-215](EL-215-damped-cushion.md).
- **Cargo (owner, "Probe for all presets first").** A fixed perch for every preset (radius 0.20–0.425 m) fails its necessary conditions at the 30 November probe's arrival of about 7 m/s (superseded by owner decision 24x's 5.5 m/s, at which the first planning step's design probe checks the narrowed cargo), so the supported cargo is narrowed to the Basketball size, radius 0.340 m (the Basketball, or a Tennis ball at 0.34).
- **OD6 (coordinator): the design probe.** The probe adopted a frame-mounted curved guide that turns the ball off the cup near a hinge angle of 70° onto two fixed perch rails, with the cup built of fingers that interleave in depth with the guide and perch so the frame and the swing never collide; a plain cup rode the ball back down. <a id="el-223-adopted-design"></a>The adopted design (candidate C1), the input to the [first planning step](#el-223-first-planning-step), in the scoop frame (origin at the pivot, metres, y up, z across the cup's depth):
  - **Depth bands.** Swing fingers (floor, back wall and lip) at |z| ≤ 0.07 and 0.19–0.31; swing side walls at |z| 0.40–0.45 and arms at 0.395–0.455; the static guide at |z| 0.09–0.17, the static perch at 0.33–0.38 and the frame's posts at 0.475–0.625. Every gap between bands is at least 0.015 m (0.02 m, except 0.015 m between the perch and the arms), so no guide, perch or post box shares a depth with a swing box at any hinge angle. The frame's base and crossbeam span every band and clear the swing by position instead: every swing point lies within 1.142 m of the pivot (the floor's outer corners, √(0.45² + 1.05²)), under the base top's 1.30 m below the pivot, and at the 80° stop the swing's highest point is 0.9848 × 0.45 − 0.1736 × 0.6 = 0.339 m above the pivot (the side walls' and back wall's top outer corners), under the crossbeam's underside at 0.92 m.
  - **Swing (0.2 kg, uniform).** Arms 0.06 × 0.6 × 0.06 at (0, −0.3, ±0.425); side walls 0.9 × 0.4 × 0.05 at (0, −0.8, ±0.425); in each finger strip (z = 0, 0.14 wide; z = ±0.25, 0.12 wide) a floor 0.9 × 0.05 at y −1.025, a back wall 0.05 × 0.4 at (0.425, −0.8) and a lip 0.05 × 0.05 at (−0.425, −0.975). Centre of mass (0.0428, −0.8281, 0); principal moments 0.0332, 0.0405 and 0.0232 kg·m² in a frame turned 0.0629 rad about z; 0.1607 kg·m² about the pivot. Hinge −5° to 80°, friction torque 0.05 N·m; restitution 0.05, friction 0.5. The interior between the side walls is 0.80 m.
  - **Frame (static).** Restitution 0, friction 0.05 (a slick guide and perch). Base 0.9 × 0.1 × 1.3 at (−0.25, −1.35, 0); posts 0.15 × 2.28 × 0.15 at (0, −0.16, ±0.55); crossbeam 0.15 × 0.06 × 1.25 at (0, 0.95, 0).
  - **Guide (z = ±0.13, 0.08 thick).** Ten plates 0.14 × 0.03, plate k (k = 0 to 9) tangent at its middle angle φ = 56.5° + 13°·k to the circle of radius 0.528 about (0.34472, −0.28925), its centre at that point plus 0.543·(sin φ, −cos φ) and turned φ about z; a hanger 0.03 × 0.68 at (0.405, 0.61) and a beam 0.42 × 0.06 at (0.21, 0.95).
  - **Perch (z = ±0.355, 0.05 thick).** Rails 0.55 × 0.03 at (0.145, −0.265), spanning x −0.13 to 0.42 with their top at y −0.25; end plates 0.03 × 1.26 at (−0.145, 0.35); beams 0.16 × 0.06 at (−0.08, 0.95).
  - **Rest height.** A ball of radius r on the rails (contact at |z| = 0.33) rests with its centre at y = −0.25 + √(r² − 0.33²); for r = 0.340 that is −0.25 + 0.082 = −0.168, and with the entry centre at −0.61 (the deck top −0.95 plus the 0.34 m sphere) the perch height is 0.442 m above entry. A perched ball is clear of the returning swing while its centre is within 0.38 m of the pivot (the back-wall tops at radius 0.72 less 0.34), which on the rails is x ≤ 0.34.
  - <a id="el-223-probe-rig"></a>**Probe rig (30 November 2026).** The scoop is placed with its pivot at world (0, 3, 0). The approach deck is one delivered Ramp part (width 1.3 m) laid level, 1.0 m long, its top at the lip top, pivot-frame y −0.95, spanning pivot-frame x −1.56 to −0.56, so it ends 0.56 m in front of the pivot, clear of the swing's front corner at −5°. The run-up is further Ramp parts (width 1.3 m) rising from the deck's far end away from the scoop, each extended 0.05 m past its joints so the joints are seamless: one 12° segment of up to 3 m, then 25° segments of at most 3.8 m each, their total drop above the deck setting the arrival speed. The Basketball rolls on its 0.34 m sphere, its only solid (its seam is printed, owner ruling of 16 December 2026), so its entry centre is pivot-frame y −0.61 (world 2.39). The deck speed is read 0.5 m before the deck's end.
  - **Measured, on the pre-kernel engine at published main `0c95d0a5`:** a Basketball arriving at 7.30 m/s (a Ramp run-up dropping 5.0 m) came to rest at x 0.169, 0.431 m above its entry centre (measured with the former seam torus, entry centre −0.60; EL-223's slice re-measures it on the sphere-only ball), with the empty cup back at −4.2°; a Tennis ball of radius 0.34 m and 1 kg arriving at 7.26 m/s rested 0.431 m above entry; one arriving at 6.53 m/s (a 4.0 m drop) also perched; a ball arriving at 2.43 m/s rode back to the deck; radius 0.345 clipped the rails' far end. No run at about 5.5 m/s was made.
- **OD9 (coordinator, game intent).** An undersize ball, outside the supported band, may fall between the perch rails and prop the returning cup: plain physics of a Basketball-only part, not a defect.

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

Sections 2 and 5 still state the plain cup that tips its ball into a Receiver. No geometry inside the part's footprint releases a ball with that cup:
- **Lift.** §2's geometry puts the Basketball's centre d = 0.975 − 0.34 = 0.635 m below the pivot; the swing is 0.2 kg with its centre of mass 0.9 m below the pivot and 0.17 kg·m² about it. The Basketball is a 1 kg solid sphere of radius 0.34 m, I = 0.04624 kg·m², rolling at P1's 5.5 m/s, so its spin opposes the swing: angular momentum about the pivot L = 1 × 5.5 × 0.635 − 0.04624 × 5.5 ÷ 0.34 = 3.49 − 0.75 = 2.74 kg·m²/s. Carried in the cup, I_tot = 0.17 + 0.635² + 0.046 = 0.619 kg·m², so ω = 4.43 rad/s and the pair keeps 6.08 J of the arrival's 21.2 J. Raising ball and swing to hinge angle θ costs (1 × 0.635 + 0.2 × 0.9) × 9.81 × (1 − cos θ) = 8.00 (1 − cos θ) J, so the pair stops near θ = 76°, short of the 80° stop, the ball's centre 0.635 × (1 − cos 76°) = 0.48 m above entry. The stale P1's 0.6 m floor, which 24x replaces, would need 1 − cos θ ≥ 0.945 (θ ≥ 87°), 7.56 J after capture, about 6.1 m/s on arrival.
- **Release.** Near the top the swing falls back at α = 0.2 × 9.81 × 0.9 × sin θ ÷ 0.17 ≈ 10.4 rad/s², 6.6 m/s² at the ball's radius, while the ball rolls along the tilted cup floor at (5/7) g sin θ ≈ 7.0 m/s², gaining about 0.4 m/s² on the cup over a floor it must cross by about 0.6 m: the cup and ball fall back together, as the planning probe observed. A passive cup on a unilateral stop does not tip its ball out at any stop angle; a release needs a fixed part that takes the ball, which is OD8's perch.
- **Width.** The cup's 0.9 m depth less its two 0.05 m side walls leaves a 0.80 m interior, against P4's entering 0.8 m ball and §2's 0.85 m cargo; the posts' inner faces at z = ±0.475 m leave a 0.95 m gap, which bounds the cup's outside width (0.9 m), not its interior.
- **Also supplied by the rewrite.** §2 gives the swing one moment (0.17 kg·m² about the pivot) where admission needs all three principal moments about its centre of mass; P5's "not moved without contact" has no observable; P1 places no Receiver relative to the raised cup, and P7 moved to EL-215 under OD8.

Needs the owner: only an acceptance change beyond OD8, the cargo answer and 24x, or the escalation above, raised from this step.

# EL-238 · Selective trap door — named-identity spec

**Current delivery (21 November 2026):** [EL-238 ledger entry](../invest/named-elements.md#element-238), ledgered 21 November 2026; no earlier spec, no legacy. Code is cited as `path:line` in checkout `spec-drafts` (`8d1d68aa`), abstraction files by file name. Values are f32; **proposed** values are starting values (D1). Native tests; browser qualification pending. Repaired 23 November 2026 against the owner decisions of 22 November 2026 ([readiness/owner-decisions-2026-11-22.md](readiness/owner-decisions-2026-11-22.md)).

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-238 · Selective trap door · Mechanical |
| Requirement anchor | [todo-220](../requirements.md#todo-220) (`sequence-task-354`) |
| Ledger entry / owner | [element-238](../invest/named-elements.md#element-238); owner **S391** (selection rule); slice `named-el-238` |
| Disposition | **Delivered as a single element in element batch 2.** Separate from [EL-109 Speed-sensitive trapdoor](EL-109-speed-trapdoor.md) (selects by speed with a sensor), [EL-058 Size grate](EL-058-size-grate.md) (size) and [EL-059 Weight tray](EL-059-weight-tray.md) (reports a weight as a signal; it does not divert). |
| Package | id `trap_door`, directory `elements/TrapDoor/` |
| Related | [CAT-034 Impact lever](CAT-034-impact_lever.md) (shape: a limited hinge with a parameter-bound mass) |
| Status | Built with native proof (`TrapDoorTests`, rows D1–D9) in element batch 2, 24 December 2026 (contract `_bmad-output/implementation-artifacts/spec-element-batch-2.md`). Independent review and publication are recorded there; browser qualification is pending post-catalogue |

## 2. Declaration

**S391 selection rule, decided here under D16:** the door selects by **weight**. It is a counterweighted flap: a light body rolls across; a heavy body tips it and falls through. Reason: the requirement itself says to test "heavy/light bodies" and warns against assuming a size filter; weight needs no sensor or power; and speed, size and material already have their own identities.

Follows `elements/ImpactLever/ImpactLeverElementDeclaration.cs`.

- **Interfaces.** `IHingeElement`, `ISceneGeometryElement`.
- **Frame (body 0, static).** An entry sill 0.62 × 0.1 × 0.92 m and an exit sill 0.3 × 0.1 × 0.92 m, 1.235 m apart and level with the closed door, joined by side rails 0.08 m wide that stand 0.15 m above the track so a ball crossing cannot leave sideways; a hinge pin through each rail; and outside each rail a ledge on which the closed door's weight stands.
- **Door (body 1).** Plate 1.18 × 0.06 × 0.9 m from the hinge, and two weights 0.25 × 0.2 × 0.16 m on arms outside the rails, 0.525 m behind the hinge line. Outside the rails they swing up past the entry sill. (An earlier draft hung one weight under the sill; it could turn only about 9° before it met the sill.) The door's whole mass is the `counterweight` parameter, a fifth of it the plate and two fifths each weight; the centre of mass is 0.299 m behind the hinge, level with it, and the inertia is that compound's.
- **Hinge.** Limited, −1.4 rad (open, hanging 80° down) to 0 (closed); no spring; friction torque 0.3 N·m; no drive.

| Parameter | Type, unit | Range | Default | Editor | Reason |
| --- | --- | --- | --- | --- | --- |
| `counterweight` | Real, kg | 1–12 | 6 | Reject, build-only | Closing torque is counterweight × g × 0.299 m. A body at the free edge (1.195 m out) tips the door when its mass exceeds 0.25 × counterweight + 0.03 kg: 1.5 kg at the default, so the Ball (1 kg) crosses and the Bowling ball (4 kg) drops |

- **Ports, stores, signal nodes.** None.
- **Presentation.** Door body binding; a gold bar on the front weight whose height follows `counterweight`.
- **Palette.** Motion, "Trap door"; order 120 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md)).

### Art and solidity

| Node | Mesh | Class |
| --- | --- | --- |
| Sills, rails, ledges | Boxes, cream `#fff8e9` (owner decision 4) | Solid, body 0 |
| Hinge pins | Cylinders, navy | Solid, body 0 |
| Door plate | Box, ochre `#d99e32` with two navy hazard stripes printed on | Solid, body 1 |
| Weights and arms | Boxes, navy | Solid, body 1 |
| Weight bar | Printed on the front weight, gold | Decorative: printed flat |

Icon: a flap hinged at one side, hanging half open, with a small weight behind the hinge. It differs from EL-109 (a door with a sensor eye) by the counterweight.

### Behaviour and numbers

| Ball | Mass | Torque at the free edge | Default door (17.9 N·m to open) |
| --- | --- | --- | --- |
| Baseball | 0.15 kg | 1.8 N·m | crosses |
| Tennis ball | 0.35 kg | 4.1 N·m | crosses |
| Ball | 1 kg | 11.7 N·m | crosses |
| Bowling ball | 4 kg | 47 N·m | drops |
| Cannonball (planned) | 6 kg | 70 N·m | drops |

- The door starts to open only when the body has rolled far enough out for its torque to exceed the closing torque, so a heavy body drops near the middle of the opening, not at the hinge.
- When the body has gone the weights close the door again. It is reusable within a Run.
- **The threshold is static.** A fast body can cross above it: the door needs time to turn. Lessons and tests therefore feed the door slowly.
- Two light bodies on the door at once add their torques and may open it together; that is physical and is a lesson, not a defect.
- **The entry is the end with the weights**, as the description says: the longer sill, on the hinge's side. From the far end a ball meets the free edge first. A clearly light one still crosses and a clearly heavy one still drops, but one just over the threshold can stop at the edge: measured, 1.9 kg at a 6 kg counterweight and 3.8 kg at 12 kg. A light ball followed closely by a heavy one can be left sitting in the doorway.
- Upside down, the weights hang the door open.

## 3. Engine capabilities

| Capability | Mark | Symbol | Test |
| --- | --- | --- | --- |
| Limited hinge with stops | present | `MechanicalContractValues.cs:149` | `ImpactLeverTests.AngularLimitsBoundary_StopsArrestTravelWithoutPenetration` |
| A load turning a hinged body only above a torque threshold | present | `MechanicalContractValues.cs:158` | `ImpactLeverTests.ASmallLoadIsHeldBelowTheFrictionTorqueAndTipsTheBeamAboveIt` |
| Hinged-body mass bound to a parameter, with range refusal | present | `ImpactLeverElementDeclaration.cs` | `ImpactLeverTests.OutOfRangeBeamMass_IsRefused` |
| A ball rolling across a hinged plate with moving collision geometry | present | contact solver | `TrapDoorTests.TheMovingDoorStaysSolid` |
| A hinged body whose declared centre of mass is offset from its hinge, held closed by gravity | present | `MassVector.Constant` (`MassFrameValues.cs`) | `TrapDoorTests.TheCounterweightHoldsTheDoorShut` |

Counts: 5 present, 0 untested, 0 narrower, 0 missing.

### Engine conformance (owner addendum, 22 November 2026)

- **Declaration data only; generic laws.** A static frame and one limited passive hinge whose body has a declared mass and an offset centre of mass. Selection is the balance of gravity torques about the hinge with hinge friction; dropping and crossing are rigid contact on a moving plate; closing again is gravity on the weights. Nothing says "if the ball is heavy, open": the door has no sensor and no rule. No element code, callback or engine branch.
- **Three layers.** Colliders (physics): 6 boxes and 2 cylinders on body 0 (2 sills, 2 rails, 2 ledges, 2 pins) and 5 boxes on the door (plate, 2 weights, 2 arms), as hidden `col_` proxies. Visuals: the art nodes, none a collider. Animation: none beyond the body pose; the weight bar follows `counterweight`. What moves each art node: the frame, nothing (static body 0); the plate with its stripes, the weights and the arms, body 1's pose.
- **Flat state.** 2 bodies; 13 colliders; 1 revolute joint; 0 drives; 0 sensors; 0 nodes; 0 stores; 1 body-pose and 1 parameter binding.
- **Performance.** The frame is a static body. The closed door sleeps with its island under `ENGINE-ISLANDS-SLEEP`'s general rule ([Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) and then costs no solver time; a ball landing on it wakes it through the contact. The part adds no sleep rule.
- **One-way flow, typing, tests.** Physics → animation → renderer; nothing writes back. Closed sets are enums, ids typed, values f32. Every acceptance row is a scenario on the production simulation.

## 4. Sources and legacy

- **Requirement.** [todo-220](../requirements.md#todo-220): "Add a hinged/selective passage. Verify its selection rule rather than guessing 'size filter'; test thresholds, heavy/light bodies and moving collision geometry."
- **Campaign.** Chapter 10 "Oddly Satisfying" (91–100), "speed-sensitive/selective trapdoor"; coverage row "… spiral delay, airlift and trapdoor variants", specialist routes 91–100. Owner decision 24e moves the first use to level **28c** in chapter 3 ([per-level allocation](readiness/campaign-coverage.md#6-per-level-allocation-and-progression-check-owner-decisions-24e-and-24f)).
- **Legacy.** None. The original game's rule is not used as a source (D15).
- **Files harvested.** None.

## 5. Acceptance outline

Tolerances: door angle ±0.05 rad; a ball crosses when it passes the end of the exit sill and drops when it is a metre below the door (exact); stall guard 10 s. The door stands on a 3° fall, so balls let go on the entry sill reach it at about 0.6 m/s. The threshold is tested by bracketing, with Tennis balls of one size whose `mass` is set either side of it.

| Row | Given / When | Then | Control and boundary | Test |
| --- | --- | --- | --- | --- |
| D1 | A Ball, or a Bowling ball, let go on the entry sill; a Pressure plate below the door feeds a Motor | The Bowling ball drops onto the plate and the Motor turns | Control: the Ball crosses and the Motor never turns | `TrapDoorTests.LightCrossesAndHeavyDrops` |
| D2 | A 1.2 kg and a 3 kg ball at the default | The 1.2 kg ball crosses, the 3 kg ball drops | Boundary: `counterweight` 1, bracketed at 0.2 and 0.6 kg, and 12, at 2.4 and 6 kg | `TrapDoorTests.TheThresholdFollowsTheCounterweight` |
| D3 | No load for 10 s, at 1 kg and 12 kg | The door stays within 0.05 rad of closed and comes to rest | — | `TrapDoorTests.TheCounterweightHoldsTheDoorShut` |
| D4 | A heavy ball, then a light one | The door opens wide, is closed again within a second, and the light ball crosses | Boundary: `counterweight` 1 | `TrapDoorTests.ItClosesAgainAfterAHeavyBall` |
| D5 | A ball dropped onto the open door while it swings down for another, or while it swings back | It meets the turning plate and does not go through it | — | `TrapDoorTests.TheMovingDoorStaysSolid` |
| D6 | Balls of one size and different mass | Only the heavy one drops: the rule is weight, not size | — | `TrapDoorTests.TheThresholdFollowsTheCounterweight` |
| D7 | Run, Reset while open, Run; Save, Load | Door closed, `counterweight` restored, and it opens again | — | `TrapDoorTests.ResetAndASaveKeepTheDoor` |
| D8 | `counterweight` 0.9, 12.1 | Refused | — | `TrapDoorTests.ValuesOutsideTheirRangeAreRefused` |
| D9 | The door sloping the other way, a 0.5 kg or a 4 kg ball let go on the far sill | The light one crosses, the heavy one drops | — | `TrapDoorTests.FromTheFarEndLightAlsoCrossesAndHeavyDrops` |

No ports, so wrong-kind connection refusal does not apply.

**Integration.** Ramp, Conveyor, Receiver, Pipe, every ball (delivered); EL-058, EL-059, EL-060, EL-109 as the other sorters (later). Levels need S8.

**Delivery.** Files: the `elements/TrapDoor/` package, `CuriousContraptions.tests/TrapDoorTests.cs` and the hand-edited registration lists.

## 6. Open questions

1. *S391 selection rule.* Resolved above under D16: weight.
2. *A latch that keeps it open after one heavy body?* Resolved by D19: no; no lesson asks for it.
3. *A declared spring rest position?* Coordinator decision 25, 22 November 2026, was checked and does not apply: the door has no spring; the counterweight closes it.

Needs the owner: nothing. For the owner's information: the selection rule was decided by game intent, not by checking the 1994 game.

## Package source binding

**Package:** trap_door.
**Named identity:** [EL-238](../invest/named-elements.md#element-238).
**Acceptance:** [todo-220](../requirements.md#todo-220), [sequence-task-354](../requirements.md#sequence-task-354).
**Decision:** [S391](../invest/scope-corrections.md#s391).
**Mode records:** Configuration=Adjustable.

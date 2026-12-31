# EL-234 · Mouse motor — named-identity spec

**Current delivery (21 November 2026):** [EL-234 ledger entry](../invest/named-elements.md#element-234), ledgered 21 November 2026; no earlier spec and no legacy to harvest. Code is cited as `path:line` in checkout `spec-drafts` (published main `8d1d68aa`); abstraction files are cited by file name and live under `CuriousContraptions.Abstractions*/`. Values are f32; **proposed** values are starting values ([D1](../invest/delivery-batches.md#3-family-level-decisions)). Tests are native; browser qualification is pending. Repaired 23 November 2026 against the owner decisions of 22 November 2026 ([readiness/owner-decisions-2026-11-22.md](readiness/owner-decisions-2026-11-22.md)).

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-234 · Mouse motor · Mechanical |
| Requirement anchor | [todo-188](../requirements.md#todo-188) (`sequence-task-367`) |
| Ledger entry / owner | [element-234](../invest/named-elements.md#element-234); owner **S349** (run duration and retrigger policy); slice `named-el-234` |
| Disposition | **Delivered as a single element in element batch 2.** Not a duplicate of the Motor: it has no electrical port, starts on an impact and runs for a set time. |
| Package | id `mouse_motor`, directory `elements/MouseMotor/` |
| Related | [CAT-042 Motor](CAT-042-motor.md), [CAT-063 Switch](CAT-063-switch.md) (impact sensing), [CAT-033 Hold timer](CAT-033-hold_timer.md), [EL-085 Rope-driven character wheel](EL-085-rope-driven-character-wheel.md) |
| Status | Built with native proof (`MouseMotorTests`, rows M1–M8) in element batch 2, 24 December 2026 (contract `_bmad-output/implementation-artifacts/spec-element-batch-2.md`). Independent review and publication are recorded there; browser qualification is pending post-catalogue |

## 2. Declaration

Shape: the Motor's rotor and drive, enabled by a strike pad through a Hold-timer window, and paid from the Battery's source store declared inside the package.

- **Interfaces.** `IHingeElement`, `ISupplyElement`, `ISignalElement`, `IContactIntegrityElement`, `ISceneGeometryElement`.
- **Stand (body 0, static).** A 1.1 × 0.1 × 0.72 m foot, two posts with a crossbar and the axle's bearing at the back, a roof 1.1 × 0.08 × 0.5 m that is the strike pad, and the mouse in the middle of the wheel. Restitution 0, friction 0.3.
- **Wheel (body 1, dynamic).** An open running wheel 0.72 m across: two rims, ten rungs, two spokes at the back, an axle that runs out to the front, and a belt wheel 0.24 m across on its end. One uniform solid of 0.5 kg; mass, centre and inertia are the drawn shape's (`CompoundInertiaTests`). Nothing touches the mouse, which stands still while the wheel turns round it.
- **Hinge.** `RevoluteTravel.Continuous`, friction torque 0.08 N·m (spins down from 6 rad/s in about 2.9 s, as the Motor). Drive: target speed `speed`, maximum torque fixed 8 N·m, rated at 12 rad/s, the largest `speed`; the store's `power` limits it, so it pushes with at most `power` ÷ `speed`.
- **Strike pad.** An integrity observer on the pad's collider alone, `EveryStrike`, minimum approach `trigger_threshold` and an impulse floor of 0.02 N·s. The Impact switch's contact node is not used: it latches on its first impact and stays latched until Reset, so the mouse could run only once.
- **Signal nodes.** An integrity node on that observer, wired by one internal edge to a timer `"run"` on `run_seconds`, `Rearm`, `BeforeNetworks`, no elapsed signal.
- **Supply graph.** Source `"stamina"` (`SupplySourceDescriptor`, `SupplyContractValues.cs:39`) → contact closed while the timer counts → consumer with `SupplyDriveTarget` on the hinge. No electrical port.

| Parameter | Type, unit | Range | Default | Editor | Reason |
| --- | --- | --- | --- | --- | --- |
| `run_seconds` | Real, s | 0.5–12 | 3 | Reject, build-only | S349: authored run duration; seconds (D10) |
| `speed` | Real, rad/s | 0–12 | 6 | Reject, build-only | The Motor's default, so Mechanical links and conveyors behave alike |
| `trigger_threshold` | Real, m/s | 0–64 | 0.8 | Clamp | The Impact switch's parameter and default |
| `stamina` | Real, J | 20–2000 | 400 | Reject | Every source is a finite ledger; 400 J is about 8 s at full load |
| `power` | Real, W | 10–120 | 48 | Reject | 8 N·m × 6 rad/s |
| `initial_charge` | Real, fraction | 0–1 | 1 | Reject | Required by the source store |
| `enabled` | Choice | Disabled, Enabled | Enabled | Reject | Required by the source store |

| Port | Domain | Direction, role | Position (m) |
| --- | --- | --- | --- |
| `Drive` | Mechanical | Output, Drive; rim radius 0.12 m on the belt wheel | (0, 0, 0.49) |

- **Events.** `IntegrityBroken`, one for each knock on the strike pad; `ElectricalPowered`, one each time the stamina source starts or stops being available.
- **Presentation.** Wheel body binding (the rungs and the belt wheel's stripe visibly turn); a lamp from `CommittedActuatorDrive`, gold while the wheel is driven, so a mouse without stamina lights nothing; four stamina marks from `CommittedCharge`, as the Battery's.
- **Palette.** Power, "Mouse motor"; order 307 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md)).

### Art and solidity

| Node | Mesh | Class |
| --- | --- | --- |
| Foot, posts, crossbar, bearing | Boxes and a cylinder; cream `#fff8e9` (owner decision 4), bearing navy | Solid, colliders on body 0 |
| Strike pad | The roof: a box, coral `#d96b58` | Solid, its own collider on body 0 |
| Wheel | Two rings, ten rungs and two spokes, sky blue `#7ebcd4`; axle and belt wheel navy | Solid, two torus, thirteen box and one cylinder collider on body 1 |
| Mouse | Body, head, two ears, a nose and a tail, ochre with a coral nose and tail, inside the wheel | Solid, five spheres and a box on body 0 |
| Lamp and stamina marks; belt stripe | Printed on the foot's front; on the belt wheel's face | Decorative: printed flat |

Icon: a wheel with a mouse in it. It differs from the Motor by the mouse and by having no power socket.

### Behaviour and numbers

1. A body striking the pad faster than `trigger_threshold` starts the timer; a knock anywhere else does nothing. While the timer counts, the store supplies the drive and the wheel turns toward `speed` with at most 8 N·m.
2. When the window ends the drive is unsupplied and the wheel spins down under bearing friction.
3. **Retrigger policy (S349, decided here under D16):** an impact during a run is ignored; expiry rearms. This is the Hold timer's rule. Every separate strike counts, so a ball still bouncing on the pad when a run ends starts another; a ball at rest does not.
4. Work comes only from `stamina`; when it is spent the wheel no longer runs until Reset. A stalled wheel does no work and spends nothing ([drive ledger](../../design/multi-domain-simulation.md#drive-ledger)); a loaded, turning wheel spends torque × angle. Unloaded running costs about 0.5 W.
5. Tick order: the strike commits with its physics tick, the node pulses in the next, and the timer boundary `BeforeNetworks` closes the contact before that tick's supply solve.

## 3. Engine capabilities

| Capability | Mark | Symbol | Test |
| --- | --- | --- | --- |
| Supplied continuous hinge drive, spin-down unsupplied | present | `MechanicalContractValues.cs:138` | `MotorTests.CuttingTheSupplySpinsTheRotorDownUnderBearingFrictionWithNoFurtherWork` |
| Repeating strike observer on one collider of a static body, as a signal | present | [Sensors §3](../../design/sensors-controllers-and-events.md#integrity-measure) | `MouseMotorTests.KnocksDuringARunAreIgnored` |
| A physical sensor feeding a timer inside one element | present | `SignalContractValues.cs:16` | `ComposedPhysicalSignalTests.PhysicalSensorDelaysOnlyItsSelectedMemoryInOneElement` |
| Timer window, busy triggers ignored, rearm | present | `SignalContractValues.cs:9` | `HoldTimerTests.BusyInputsDoNotExtendAndExpiryRearmsWithoutAnyOutput` |
| Finite source store | present | `ElectricalContractValues.cs:31` | `ElectricalSupplyTests.UnfamiliarSourcesShareTheSameFiniteAllocationLaw` |
| Mechanical Drive port and Mechanical link | present | `PortDescriptor.cs:20` | `ReverseTransmissionTests.CatalogueMotorDrivesEveryCurrentPairing` |
| A source, a timer contact and a drive consumer in one package with no electrical port | present | `SupplyContractValues.cs` | `MouseMotorTests.AKnockRunsTheWheelForItsTime` |
| Drive work debiting a package-internal source store | present (`ENGINE-ROW-KERNEL`) | [drive ledger](../../design/multi-domain-simulation.md#drive-ledger) | `MouseMotorTests.StaminaIsFinite` |

Counts: 8 present, 0 untested, 0 narrower, 0 missing.

### Engine conformance (owner addendum, 22 November 2026)

- **Declaration data only; generic laws.** A static stand, one hinged wheel with a supplied velocity drive, one strike observer whose node is wired to one timer, one source store, one contact and one rim port. The start is the integrity-observer rule; the run window is the timer rule closing a supply contact; turning is the drive law; `stamina` is the supply network's finite-store ledger; spin-down is hinge friction. Nothing says "when struck, spin": a sensor feeds a timer that closes a contact. No element code, callback or engine branch.
- **Three layers.** Colliders (physics): on the stand 6 boxes (foot, crossbar, strike pad, two posts, the mouse's tail), 5 spheres (mouse) and the bearing's cylinder; on the wheel 2 rings, 13 boxes and the belt wheel's cylinder, as hidden `col_` proxies. Visuals: the art nodes, none a collider. Animation: the lamp follows the committed drive and the marks the committed charge; neither writes back. What moves each art node: stand, mouse and the foot's prints, nothing (static body 0); wheel, axle and belt wheel, body 1's pose.
- **Flat state.** 2 bodies; 28 colliders; 1 revolute joint; 1 drive; 1 strike observer; 2 signal nodes and 1 internal edge; 1 source store; 1 contact; 1 consumer; 1 body-pose and 15 driver bindings.
- **Performance.** The stand is a static body. A stopped wheel sleeps with its island under `ENGINE-ISLANDS-SLEEP`'s general rule ([Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) and then costs no solver time, while the pad's observer and the timer stay active. The timer closing the supply contact wakes it through the row rule, and the running drive's non-zero target speed holds it awake. The part adds no sleep rule. The sensor is one collider's contacts, not a region scan.
- **One-way flow, typing, tests.** Physics → animation → renderer; nothing writes back. Closed sets are enums, ids typed, values f32. Every acceptance row is a scenario on the production simulation.

## 4. Sources and legacy

- **Requirement.** [todo-188](../requirements.md#todo-188): "Add a distinct mechanical source, not a disguised electrical switch. Animate the wheel; author run duration and retrigger policy."
- **Campaign.** Chapter 4 "Gears of an Idea" (31–40), "impact-started mouse-motor role"; [sequence-task-277](../requirements.md#sequence-task-277) lists it among drive sources.
- **Legacy.** None.
- **Files harvested.** None.

## 5. Acceptance outline

Tolerances: the run window is a timer contract, asserted to ±1 tick; wheel speed within 10 % of `speed` once reached; "stopped" is below 0.1 rad/s; stall guard 20 s.

| Row | Given / When | Then | Control and boundary | Test |
| --- | --- | --- | --- | --- |
| M1 | Bowling ball dropped on the pad from 0.5 m | The wheel reaches `speed` and the drive is supplied for `run_seconds`, then the wheel stops | Control: no impact, or the same drop on the foot of an upside-down mouse: the wheel never turns. Boundary: an impact just under and just over the threshold | `MouseMotorTests.AKnockRunsTheWheelForItsTime` |
| M2 | A second impact during the run; a third after it | One run for the first two, a second for the third | Boundary: `run_seconds` 0.5 and 1 | `MouseMotorTests.KnocksDuringARunAreIgnored` |
| M3 | Mechanical link to a Conveyor carrying a Ball | The ball is carried off the belt | Control: Mechanical link removed | `MouseMotorTests.ItDrivesAConveyor` |
| M4 | `stamina` 20 J, linked to a Conveyor dragging a held 3 kg Weight, struck twice | Drive work never exceeds 20 J and, once it is spent, a later impact does not turn the wheel | Control: `stamina` 400 J runs again on the next impact | `MouseMotorTests.StaminaIsFinite` |
| M8 | A knock on a mouse with no stamina at the start, or on one switched off | The wheel stands still and the lamp stays dark | Control: a full, enabled mouse: the lamp is gold during the run and dark after it | `MouseMotorTests.TheLampIsGoldOnlyWhileItDrivesTheWheel` |
| M5 | A Battery wired toward it | No electrical socket exists; the connection is refused | — | `MouseMotorTests.ItHasNoElectricalSocket` |
| M6 | Reset mid-run; Save, Load | Wheel at rest, timer ready, store full; parameters and Mechanical link restored; no stale run | — | `MouseMotorTests.ResetMidRunLeavesNoStaleRun` |
| M7 | Each setting just outside its range | Refused | — | `MouseMotorTests.ValuesOutsideTheirRangesAreRefused` |

**Integration.** Conveyor, Reverse transmission, Clutch, Wound spring, Fan shaft mode (delivered); EL-232 Gears and EL-233 Generator (later). A level that places it also needs S8.

**Delivery.** Files: the `elements/MouseMotor/` package, `CuriousContraptions.tests/MouseMotorTests.cs` and the hand-edited registration lists.

## 6. Open questions

1. *S349 run duration and retrigger policy.* Resolved under D16: duration is the `run_seconds` parameter; impacts during a run are ignored; expiry rearms.
2. *Is an internal supply graph a "disguised electrical switch"?* Resolved: no. The player sees no socket, wire or lamp; the graph is how any paid drive is declared.
3. *Seven parameters.* Resolved by D11: all editable unless the level locks them; lessons lock the four store values.

Needs the owner: nothing.

## Package source binding

**Package:** mouse_motor.
**Named identity:** [EL-234](../invest/named-elements.md#element-234).
**Acceptance:** [todo-188](../requirements.md#todo-188), [sequence-task-367](../requirements.md#sequence-task-367).
**Decision:** [S349](../invest/scope-corrections.md#s349).
**Mode records:** Configuration=Adjustable.

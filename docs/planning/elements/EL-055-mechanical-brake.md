# EL-055 · Mechanical brake — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-055). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-055 · Mechanical brake · Mechanical. The player sees "Brake" |
| Requirement anchor | [element-055](../requirements.md#element-055) (`sequence-task-608`); scope index [todo-375](../requirements.md#todo-375) |
| Owner | [S341](../invest/scope-corrections.md#s341); slice `named-el-055` |
| Disposition | Single element. The [Clutch](CAT-018-clutch.md) joins two shafts and lets a load go when it opens; the brake holds the load where it is |
| Package | id `brake`, directory `elements/MechanicalBrake/` |

## 2. Declaration

- **Interfaces.** `IHingeElement`, `ISupplyElement`, `ISceneGeometryElement`.
- **Stand (body 0, static).** A foot, a back plate 1.2 × 1 × 0.2 m, two pad blocks beside the drum, a lamp and a socket.
- **Drum (body 1, hinge).** A drum of radius 0.36 m with two belt pulleys of radius 0.22 m in front of it, one behind the other, on one shaft along Z. 0.5 kg of one density. It turns without end, with a drag of 0.02 N·m·s.
- **Drive.** Target speed 0, at most `torque_capacity`, supplied. Holding a shaft that stands still does no work, so it uses no energy. Its greatest speed is 0.01 rad/s. That number limits no movement; it only sizes the power that the brake asks of its Battery: 0.3 W by default and 2 W at 200 N·m. A Battery shares its power among what its parts ask for, so a brake that asked for a motor's speed would take power from the others and use none of it.
- **Ports.** `DriveIn` "Turning in" on the inner pulley, `Drive` "Turning out" on the outer one, and `PowerIn` "Power in". A belt from each pulley passes through; the brake is the middle of the train.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `torque_capacity`, "Holding force" | Real, N·m | 1 to 200 | 30 | Above the Motor's default torque. 200 holds the strongest motor |

- **Presentation.** While it holds, the pads come out to the drum and the lamp turns from slate to gold.
- **Palette.** Power, order 305. **Icon:** a drum between two pads.
- **Art.** Navy foot, blue plate, pale steel drum with printed navy marks that show it turn, slate pulleys with ochre flanges, coral pads. Marks and the pads' faces are printed; every other drawn solid has its collider.

**Decision.** Power applies the brake. A brake that holds without power is made with a Neither gate in front of it (row C6), so one part does both.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Two supplied drives against each other in one belt train | present | `MechanicalBrakeTests.OnlyAPoweredBrakeHoldsTheMotorAndItsLoad` |
| A supplied drive with target speed 0 that costs nothing at rest | present | `ATurningShaftStopsAndStaysStopped` |

Nothing is missing. **Conformance:** declaration data only; hinge, drive, supply and belt laws. No element code, callback or engine branch.

## 4. Sources

[element-055](../requirements.md#element-055): "Dissipative contact restrains a supplied shaft or carrier"; "Released brake permits motion; restraint cannot generate shaft work".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| C1, C2, C7 | With power the brake holds a Motor, the Conveyor behind it and the ball on that | The same machine without power for the brake runs and carries the ball | `MechanicalBrakeTests.OnlyAPoweredBrakeHoldsTheMotorAndItsLoad` |
| C3 | Power stops a turning shaft, which never turns back; the brake uses no energy | — | `ATurningShaftStopsAndStaysStopped` |
| C4, C5 | It holds a motor a tenth weaker than itself and slips against one a tenth stronger | Lowest and highest force | `TheBrakeHoldsBelowItsForceAndSlipsAboveIt` |
| C6 | Behind a Neither gate it holds until the gate gets power | Again after a Reset and a load | `AGateMakesTheBrakeLetGoOnAnOrder` |
| C10, C11 | A force outside its range, power on the shaft and a belt on the socket are refused | — | `WrongSettingsAndWiresAreRefused` |
| C12 | The lamp is lit while the brake has power | — | `TheLampShowsThatTheBrakeHolds` |
| C13 | Markings are printed flat, every drawn solid is solid, and the drum's mass data are its solids' own | — | `VisibleSolidColliderTests` and `CompoundInertiaTests` rows |
| C14 | At its greatest force it stops the strongest, fastest Motor with a Cannonball on the Conveyor, holds both, and lets go without power | One ordinary Battery each | `ItStopsAndHoldsTheStrongestMotorWithItsLoad` |
| C15 | A holding brake leaves the power of its ordinary Battery to a default Airlift, which lifts a Basketball | Default and greatest force; no brake on the Battery | `AHoldingBrakeLeavesThePowerToTheOtherParts` |
| C16 | On one ordinary Battery with its motor, the brake holds the motor | Without the brake's wire the motor runs | `OnOneBatteryTheBrakeHoldsItsMotor` |
| C17 | A slipping brake keeps its whole force at speed: a motor that turns it at 12 rad/s against 30 N·m pays 360 W | It uses no energy | `ASlippingBrakeKeepsItsForceAtSpeed` |

## 6. Open questions

None.

## Package source binding

**Package:** brake.
**Named identity:** [EL-055](../invest/named-elements.md#element-055).
**Acceptance:** [element-055](../requirements.md#element-055), [sequence-task-608](../requirements.md#sequence-task-608).
**Decision:** [S341](../invest/scope-corrections.md#s341).
**Mode records:** Configuration=Adjustable.

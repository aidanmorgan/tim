# EL-222 · Supplied pinball flipper — named-identity spec

**Current delivery (21 November 2026):** [EL-222 ledger entry](../invest/named-elements.md#element-222), ledgered 21 November 2026; no earlier spec and no legacy to harvest. Code is cited as `path:line` in checkout `spec-drafts` (published main `8d1d68aa`); abstraction files are cited by file name and live under `CuriousContraptions.Abstractions*/`. Values are f32; **proposed** values are starting values ([D1](../invest/delivery-batches.md#3-family-level-decisions)). Tests are native; browser qualification is pending. Repaired 23 November 2026 against the owner decisions of 22 November 2026 ([readiness/owner-decisions-2026-11-22.md](readiness/owner-decisions-2026-11-22.md)).

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-222 · Supplied pinball flipper · Mechanical |
| Requirement anchor | [todo-410](../requirements.md#todo-410) (`sequence-task-375`) |
| Ledger entry / owner | [element-222](../invest/named-elements.md#element-222); slice `named-el-222`, no earlier S owner |
| Disposition | **Delivered as a single element in element batch 2.** Distinct from the Bumper (radial, unaimed) and the Boxing glove (linear, one timed punch). |
| Package | id `flipper`, directory `elements/Flipper/` |
| Related | [CAT-042 Motor](CAT-042-motor.md) (supplied hinge drive), [CAT-034 Impact lever](CAT-034-impact_lever.md) (limited hinge), [EL-237 Boxing glove](EL-237-boxing-glove.md), [CAT-015 Bumper](CAT-015-bumper.md) |
| Status | Built with native proof (`FlipperTests`, rows F1–F9) in element batch 2, 24 December 2026 (contract `_bmad-output/implementation-artifacts/spec-element-batch-2.md`). Independent review and publication are recorded there; browser qualification is pending post-catalogue |

## 2. Declaration

Shape: the Impact lever's limited hinge (`elements/ImpactLever/ImpactLeverElementDeclaration.cs:89`) with the Motor's supplied drive (`elements/Motor/MotorElementDeclaration.cs:113`).

- **Interfaces.** `IHingeElement` (`MechanicalContracts.cs:25`), `ISupplyElement` (`ElectricalContracts.cs:11`), `ISceneGeometryElement` (`SceneGeometry.cs:10`).
- **Base (body 0, static).** A 0.5 × 0.1 × 0.8 m foot, two 0.36 × 0.3 × 0.1 m cheeks level with the paddle's top, the axle through them and a socket stud at each port. Restitution 0, friction 0.3.
- **Paddle (body 1, dynamic).** Board 1.0 × 0.2 × 0.5 m from the pivot, with a rounded hub and tip of radius 0.1 m, so it reaches 1.1 m; mass 0.6 kg; centre of mass 0.5 m from the pivot; box inertia. Restitution 0.3, friction 0.4.
- **Hinge.** `RevoluteTravel.Limited`, 0 to 0.873 rad (50°). Stiffness fixed 6 N·m/rad and damping fixed 0.4 N·m·s/rad toward 0 (the return spring); friction torque 0; initial angle 0. Drive: target speed `strike_speed`, maximum torque 60 N·m, rated at 8 rad/s (480 W, the strongest Battery). On a default 120 W Battery the paddle pushes with 120 W ÷ `strike_speed`: 24 N·m at the default 5 rad/s and 15 N·m at 8 rad/s. The earlier 24 N·m and 12 rad/s range left the setting useless: at 12 rad/s a default Battery could not lift a Ball at all, and the strongest Battery threw it no higher than the default did.
- **Return when upside down.** The spring's zero is the rest angle and it pulls with no preload, so a flipper mounted upside down hangs about 25° open under its paddle's weight. A strike still drives it to the stop.
- **Supply graph.** `PowerIn` feeds a junction; the junction powers an And node and is its first condition, and `StrikeIn` is the second; the node's output supplies the consumer that drives the hinge. The drive is supplied only while both are on, and the command pays for nothing.

| Parameter | Type, unit | Range | Default | Editor | Reason |
| --- | --- | --- | --- | --- | --- |
| `strike_speed` | Real, rad/s | 2–8 | 5 | Reject, build-only | A faster strike pushes less hard on the same Battery. Measured, a 1 kg Ball 0.8 m out: it rises 0.80 m at 2 rad/s, 1.11 m at 5 rad/s and 0.53 m at 8 rad/s on a default Battery, and 2.76 m at 8 rad/s on a 480 W one |

| Port | Domain | Direction, role | Position (m) | Meaning |
| --- | --- | --- | --- | --- |
| `PowerIn` | Electrical | Input, PowerIn | (−0.2, −0.25, 0.4) | Supply |
| `StrikeIn` | Electrical | Input, PowerIn | (0.2, −0.25, 0.4) | Strike while on; hold while held |

- **Presentation.** Paddle body binding; indicator from `CommittedActuatorDrive` (slate to gold, as the Motor lamp).
- **Palette.** Power, "Flipper"; order 310 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md)).

### Art and solidity

| Node | Mesh | Class |
| --- | --- | --- |
| Foot, cheeks, axle, socket studs | Boxes, a cylinder and spheres; cheeks cream `#fff8e9` (owner decision 4), the rest navy | Solid, body 0 |
| Paddle: board, hub, tip | A box and two cylinders, coral `#d96b58` with a gold tip | Solid, body 1 |
| Lamp | Disc printed on the front cheek | Decorative: printed flat |

Icon: a tapered paddle with a pivot dot and a sweep arc. It differs from the Impact lever (centre pivot, balanced beam) by the end pivot and taper.

### Behaviour and numbers

1. `StrikeIn` on with supply: the drive sweeps the paddle to the upper stop and keeps pressing it there with at most 60 N·m (hold; [drive ledger](../../design/multi-domain-simulation.md#drive-ledger)).
2. `StrikeIn` off, or supply lost: the drive is unsupplied and the spring (5.2 N·m at 50°) returns the paddle in about 0.4 s. Power loss during a hold therefore drops whatever the paddle was holding.
3. A blocked paddle pushes with at most 60 N·m and transfers no more energy than the drive work.
4. Tick order: electrical at tick start (L2T, [Physics Core §4](../../design/physics-core-and-soa.md#solver-model)); the drive acts in the same tick's physics (as the Motor).

## 3. Engine capabilities

| Capability | Mark | Symbol | Test |
| --- | --- | --- | --- |
| Limited hinge with stops | present | `MechanicalContractValues.cs:149` | `ImpactLeverTests.AngularLimitsBoundary_StopsArrestTravelWithoutPenetration` |
| Supplied velocity drive with a torque bound | present | `MechanicalContractValues.cs:138` | `RevoluteDriveTests.ASuppliedDriveSpinsTheRotorUpAtItsTorqueBoundThenHoldsTheTargetSpeed` |
| A stalled drive's work stays within the [stalled-work tolerance](../../testing-guidance.md#stalled-work-tolerance) ([drive ledger](../../design/multi-domain-simulation.md#drive-ledger)); overloaded drive adds none | present | same | `RevoluteDriveTests.AStalledDriveIsNotChargedAsIfItTurnedWhileItsShaftIsBlocked` |
| Supply lost: no torque, no kick | present | same | `RevoluteDriveTests.CuttingTheSupplyStopsTheDriveWithoutAKick` |
| A gate between supply and a drive consumer | present | `SupplyContractValues.cs:41` | `MotorTests.AMotorSuppliedThroughAnEitherGateRunsOnlyWhileTheGateIsOn`; `ComposableSupplyRoutingTests.LogicProvenanceFundsNoWorkWhilePowerSourceFundsWork` |
| A supplied drive on a limited hinge, pressing its stop | present | `BundleValidator.cs` | `FlipperTests.ItHoldsUntilThePowerOrTheCommandGoes` |
| A constant axial spring on a limited hinge | present | `WorkshopPhysicsEngine.cs` | `FlipperTests.ItHoldsUntilThePowerOrTheCommandGoes` |
| A supplied drive's work debited from its source within the source's power limit | present (`ENGINE-ROW-KERNEL`) | [drive ledger](../../design/multi-domain-simulation.md#drive-ledger) | `FlipperTests.EverySpeedLiftsTheBallAndAStrongerBatteryThrowsItHigher` |

Counts: 8 present, 0 untested, 0 narrower, 0 missing.

### Engine conformance (owner addendum, 22 November 2026)

- **Declaration data only; generic laws.** A static pivot block, one limited sprung hinge with a supplied velocity drive, one logic node and two ports: the Impact lever's hinge with the Motor's drive. Strike and hold are the drive law pressing the hinge limit within its declared torque; the return is the hinge spring law; "supply and command" is the supply network's gate rule; what the ball does is rigid contact. No element code, callback or engine branch.
- **Three layers.** Colliders (physics): 4 boxes, 3 cylinders and 2 spheres as hidden `col_` proxies. Visuals: the art nodes, none a collider. Animation: one indicator binding from the committed actuator drive. What moves each art node: foot, cheeks and axle, nothing (static body 0); paddle, body 1's pose; lamp, the driver binding only.
- **Flat state.** 2 bodies; 9 colliders; 1 revolute joint; 1 drive; 0 sensors; 1 junction, 1 logic node; 1 consumer; 0 stores; 1 body-pose and 3 driver bindings.
- **Performance.** The same primitive count as the Impact lever. The block is a static body. A paddle at rest on its lower stop sleeps with its island under `ENGINE-ISLANDS-SLEEP`'s general rule (delivered, `f28772b1`; [Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) unless a drive row holds it awake, and then costs no solver time. While `StrikeIn` holds the paddle up, the velocity drive presses the stop at its non-zero target speed and holds the island awake; a change of `StrikeIn` or supply wakes a sleeping paddle through the row rule. The part adds no sleep rule. The tip reaches at most 5.5 m/s at the default and 8.8 m/s at the maximum; thin targets rely on the engine's speculative contacts ([numeric authority](../../design/physics-core-and-soa.md)), not on a check in this part. (Revised 21 December 2026: ENGINE-ISLANDS-SLEEP delivered at `f28772b1`.)
- **One-way flow, typing, tests.** Physics → animation → renderer; nothing writes back. Closed sets are enums, ids typed, values f32. Every acceptance row is a scenario on the production simulation.

## 4. Sources and legacy

- **Requirement.** [todo-410](../requirements.md#todo-410): "Battery supplies bounded pivoted paddle; independent signal commands strike/hold, spring returns it. Distinct from radial bumper and linear boxing glove."
- **Campaign.** Chapter 5 (41–50), "pinball flipper"; coverage row "Pusher, boxing glove, flipper, …".
- **Legacy.** None.
- **Files harvested.** None.

## 5. Acceptance outline

Tolerances: angle ±0.05 rad (3°, a tenth of the visible sweep is 5°); speeds as floors and ratios; stall guard 10 s.

| Row | Given / When | Then | Control and boundary | Test |
| --- | --- | --- | --- | --- |
| F1 | A Ball on the paddle 0.8 m from the pivot; a default Battery; `StrikeIn` on | The paddle reaches 50° and the ball leaves at 3 m/s or more | Control: no supply, or no command: the paddle stays within 0.05 rad of rest. Boundary: 2 and 8 rad/s | `FlipperTests.ACommandWithSupplyStrikes`, `FlipperTests.EverySpeedLiftsTheBallAndAStrongerBatteryThrowsItHigher` |
| F2 | `StrikeIn` held 3 s with a ball rolling down a table against the raised paddle | The ball stays behind it | Control: release the command and the ball passes | `FlipperTests.AHeldCommandHoldsTheBall` |
| F3 | Supply or command cut during a hold | The paddle returns to rest within 2 s | — | `FlipperTests.ItHoldsUntilThePowerOrTheCommandGoes` |
| F4 | A slab over the sweep | The paddle stops at it, and in the next second the drive draws under 1.2 J (failure: a blocked flipper draining its Battery as if it swung) | Control: F1 | `FlipperTests.ABlockedPaddleStopsAndIsNotChargedAsIfItSwung` |
| F5 | A Tennis ball 0.3 m from the pivot and 0.95 m from it | The tip throws it at least half as high again as the hinge | — | `FlipperTests.TipHitsOutpaceHingeHits` |
| F6 | A ball rolling down a table toward the paddle; the strike early, on time, late | Only the on-time strike sends the ball back up | — | `FlipperTests.TimingDecidesTheShot` |
| F7 | Impact switch → Delay → Hold timer → `StrikeIn` | The delayed command strikes the passing ball | Control: Delay unwired | `FlipperTests.TimingDecidesTheShot` |
| F8 | Run, Reset, Run; Save, Load | Authored pose, parameter and wires restored | — | `FlipperTests.ResetAndASaveKeepTheMachine` |
| F9 | Activation wire into `StrikeIn`; Mechanical link into `PowerIn`; `strike_speed` 1.9, 8.1 | Refused | — | `FlipperTests.WrongConnectionsAndSettingsAreRefused` |

The requirement's "beam receiver" collaborator is optical and undelivered; F7 uses an Impact switch and is repeated with a light receiver in that part's slice. There the receiver couples only through observation → signal node → signal-state contact, under one receiver law for all light (owner decision 9, 22 November 2026); see [EL-176 Red laser emitter](EL-176-red-laser-emitter.md) section 10.

**Integration.** Battery, Hold timer, Delay, Funnel, Ball detector (delivered); optical receivers (after `ENGINE-OPTICAL`). A level that places it also needs S8.

**Delivery.** Files: the `elements/Flipper/` package, `CuriousContraptions.tests/FlipperTests.cs` and the hand-edited registration lists.

## 6. Open questions

1. *Command kind: pulse or level?* Resolved under the standing delegation: an electrical level, because the requirement asks for strike and hold and for "sustained commands"; a pulse cannot hold.
2. *Is a position drive needed?* Resolved: no. A velocity drive against a stop gives strike and hold with existing rules; a position drive would be a second rule for the same behaviour.
3. *A declared spring rest position?* Not needed upright or on a table: the spring's zero is the rest angle. A preload would only close the upside-down flipper; it belongs to `ENGINE-JOINT-KINDS` if a lesson ever needs it.

Needs the owner: nothing.

## Package source binding

**Package:** flipper.
**Named identity:** [EL-222](../invest/named-elements.md#element-222).
**Acceptance:** [todo-410](../requirements.md#todo-410), [sequence-task-375](../requirements.md#sequence-task-375).
**Mode records:** Configuration=Adjustable.

# EL-079 · Electric mixer — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-079). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-079 · Electric mixer · Specialist |
| Requirement anchor | [element-079](../requirements.md#element-079) (`sequence-task-632`); scope index [todo-218](../requirements.md#todo-218) |
| Owner | [S649](../invest/scope-corrections.md#s649); slice `named-el-079` |
| Disposition | Single element. The [Motor](CAT-042-motor.md) turns other parts; the mixer collects balls in a bowl and throws them out when it gets power |
| Package | id `mixer`, directory `elements/Mixer/` |

## 2. Declaration

- **Interfaces.** `IHingeElement`, `ISupplyElement`, `ISceneGeometryElement`.
- **Bowl (body 0, static).** Six sides round an open middle 1.7 m across, on a floor 2.4 × 0.1 × 2.2 m. Four sides are 0.5 m high. Two neighbours, toward +X and 60° further round to the back, are sills 0.1 m high. A column at −X carries the motor head over the bowl.
- **Paddle (body 1, hinge).** A bar 1.4 × 0.3 × 0.04 m on a spindle, 0.8 kg of one density. It turns without end about the upright axis, from +X toward the back.
- **Drive.** `speed`, at most `torque`, stopping acceleration as the Motor's; supplied.
- **Known limit.** It asks its Battery for its turning force at 10 rad/s, 80 W by default, also while it is blocked or has little to push. The Battery shares its power among all requests, used or not, so another part on the same ordinary Battery may get too little, and the mixer itself gets 20 W beside a default Motor. A default Airlift still lifts a Basketball beside it. The description tells the player to give the mixer a Battery of its own. The rule is the engine's: [deferred work](../../../_bmad-output/implementation-artifacts/deferred-work.md#idle-parts-keep-their-share).
- **Port.** `PowerIn` "Power in" on the column.
- **Material.** The bowl has friction 0.05 and no bounce, so that balls slide past the corners instead of jamming the paddle.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `speed`, "Speed" | Real, rad/s | 1 to 10 | 6 | A slow paddle only stirs. It can be set during a Run |
| `torque`, "Turning force" | Real, N·m | 1 to 12 | 8 | 12 N·m at 10 rad/s is 120 W, all that an ordinary Battery gives |

- **Presentation.** The paddle follows its body. The lamp on the head turns from slate to gold while the motor turns it.
- **Palette.** Power, order 342. **Icon:** a stand mixer over a bowl.
- **Art.** Cream bowl with two coral sills on a navy floor, blue column and head, slate paddle with a printed gold stripe on each face.

**Decisions.** A square bowl kept balls in its corners, so it has six sides. With one low side the paddle pressed a Basketball against the end of the next high side and stood still; with two it goes out. Nothing is processed: the source's "processed result" is the balls' own motion.

## 3. Engine capabilities

Supplied hinge drive, contact and rolling: present. Nothing is missing. **Conformance:** declaration data only. Two bodies (one moving), one hinge, no sensor or store. No element code, callback or engine branch.

## 4. Sources

[element-079](../requirements.md#element-079): "Supplied rotating tool moves material through actual torque and contact"; "Stall or missing contents cannot create a processed result".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A10, A12 | With power the paddle throws a Basketball and two Tennis balls out over the sills, and the Battery pays | Again after a Reset and a load | `MixerTests.APoweredPaddlePushesTheBallsOut` |
| A2 | Without power every ball stays | — | `WithoutPowerTheBallsStay` |
| A4 | A Wall a quarter of a turn on stops the turning paddle, which then uses no energy | — | `ABlockedPaddleStandsStill` |
| A5–A7 | A slow paddle pushes a Tennis ball and a Bowling ball round and leaves them in | The default speed throws the same Tennis ball out | `ASlowPaddleOnlyStirs` |
| A8 | A speed set during Run takes effect, and Reset brings the authored one back | — | `TheSpeedCanBeSetDuringRun` |
| A9 | Settings outside their range and a signal at Power in are refused | — | `WrongSettingsAndWiresAreRefused` |
| A11 | An almost empty Battery stops the paddle and the balls stay | — | `AnEmptyBatteryStopsThePaddle` |
| A13 | Stripes are printed flat, every drawn solid is solid, and the paddle's mass data are its solids' own | — | `TheStripesArePrintedOnThePaddle`; `VisibleSolidColliderTests` and `CompoundInertiaTests` rows |
| A14 | At its greatest speed, on one ordinary Battery, a Cannonball anywhere beside the paddle does not stop it | Default and greatest force | `TheHeaviestBallDoesNotStopIt` |
| A15 | When the power goes, the paddle comes to rest, the lamp goes out and the ball stays in; when it returns, the paddle goes on | — | `ItGoesOnWhereItStopped` |

A Bowling ball at the default speed may stay in or go, depending on how it lies; no row claims either.

## 6. Open questions

None.

## Package source binding

**Package:** mixer.
**Named identity:** [EL-079](../invest/named-elements.md#element-079).
**Acceptance:** [element-079](../requirements.md#element-079), [sequence-task-632](../requirements.md#sequence-task-632).
**Decision:** [S649](../invest/scope-corrections.md#s649).
**Mode records:** Configuration=Adjustable.

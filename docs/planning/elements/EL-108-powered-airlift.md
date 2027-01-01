# EL-108 · Powered airlift — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-108). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-108 · Powered airlift · Mechanical. The player sees "Airlift" |
| Requirement anchor | [element-108](../requirements.md#element-108) (`sequence-task-661`); scope index [todo-248](../requirements.md#todo-248) |
| Owner | [S480](../invest/scope-corrections.md#s480); slice `named-el-108` |
| Disposition | Single element. The Fan blows across open space; the airlift raises a ball inside a tube, up to 7 m, and hands it to a pipe |
| Package | id `airlift`, directory `elements/Airlift/` |

## 2. Declaration

- **Interfaces.** `IAirflowSourceElement`, `ISupplyElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`, `ISnapSocketElement`. One static body.
- **Foot.** A blower housing 1.6 × 0.6 × 1.6 m, whose top is the floor a ball stands on, and a clear room 1.3 m high round it with a round mouth toward −X, bore radius 0.65 m, its middle 1.25 m up.
- **Tube.** Clear, bore radius 0.65 m, from 1.9 m up to 1 m below the exit height.
- **Head.** A clear bend of centreline radius 1 m that turns the ball by 97.5°. The upper mouth therefore slopes down by 7.5°, so a ball still rolls on when it arrives slowly. A level mouth let balls stop in the next pipe.
- **Air.** One airflow source on the floor, straight up, as long as the exit height, 0.8 m in radius, 4 m/s, `force` at rest. The walls stop it everywhere but inside.
- **Ports.** One electrical input `PowerIn` "Power in" on the housing. Both mouths join pipes.
- **Material.** Restitution 0.1, friction 0.3.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `height`, "Exit height" | Real, m | 3 to 7 | 4 | The foot and the bend need 2.9 m; 7 m is the bench's useful height |
| `force`, "Force" | Real, N | 0 to 60 | 20 | A Basketball weighs 9.8 N, a Bowling ball 39.2 N |

- **Presentation.** The blades on the housing turn with the flow. The tube stretches and the head rises with the exit height.
- **Palette.** Power, order 304. **Icon:** a tube with a bend on a blower, and a ball inside.
- **Art.** Slate housing, clear blue tube, cream collars. Blades and grille are printed; every other drawn solid has its collider.

### Behaviour and numbers

- The push falls to nothing as a ball nears 4 m/s, and is only paid for while a ball takes it. An empty tower uses no energy.
- 9 N leave a Basketball on the floor; the default 20 N raise it. A Bowling ball goes up at 60 N with a Battery that may give 60 N × 4 m/s = 240 W. A Cannonball weighs 58.9 N and stays down, whatever the Battery gives.
- One ball at a time. Two share the force.
- **Air speed.** 4 m/s keeps the request small: 20 N × 4 m/s = 80 W by default, also while the tower is empty. Beside a second Airlift, an Electric mixer or a Linear pusher on one ordinary Battery it still lifts a Basketball. Air of 8 m/s asked for 112 W at 14 N and did not.
- **Known limit.** A Battery shares its power among all requests, used or not. A default Motor asks for 400 W, so beside it the Airlift gets 20 of the 120 W, which is 5 N, and lifts no Basketball. The description tells the player to give it a Battery of its own. The rule is the engine's: [deferred work](../../../_bmad-output/implementation-artifacts/deferred-work.md#idle-parts-keep-their-share).

**Decisions.** The drafted flat roof with a slanting board became a round bend, because the board stopped the ball. The tube is clear, so that the player sees the ball rise.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Powered airflow source, blocked by solids, paid by the work it does | present | `AirliftTests.OnlyWhatIsInsideIsBlown` |
| Hollow tube and part-torus colliders that follow a setting | present | `APoweredBallGoesUpAndOut` |

Nothing is missing. **Conformance:** declaration data only; airflow, supply and contact laws. No element code, callback or engine branch.

## 4. Sources

[element-108](../requirements.md#element-108): "Supplied airflow lifts compatible cargo through a physical passage"; "Insufficient airflow cannot lift the load".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1 | With power a light ball goes up and out, from anywhere on the floor | Without a supply it stays. Lowest and highest tower | `AirliftTests.APoweredBallGoesUpAndOut` |
| A2 | It sorts by weight: 9 N against 14 N for a Basketball, 20 N against 60 N for a Bowling ball | A Battery limited to 120 W does not raise the Bowling ball at 60 N, but does raise a Tennis ball. A Cannonball stays down at 60 N and 480 W | `TheForceDecidesWhatRises` |
| A3 | A ball beside or above the tower is not moved, and an empty tower costs nothing | — | `OnlyWhatIsInsideIsBlown` |
| A4 | When the supply goes on the way up, the ball falls back; when it returns, the ball rises | — | `ABallFallsBackWhenThePowerStops` |
| A5 | A ball from a Ramp goes in at the foot and leaves through a Pipe on the upper mouth | Again after a Reset and a load | `BallsRollInAndOutThroughPipes` |
| A6 | Settings outside their range and a signal at Power in are refused | — | `WrongSettingsAndWiresAreRefused` |
| A7 | Both mouths join pipes | — | `TubeMouthSnapTests` rows |
| A8 | Markings are printed flat, and every drawn solid is solid | — | `VisibleSolidColliderTests` row |
| A9 | On one ordinary Battery with an idle second Airlift, Electric mixer or Linear pusher a Basketball still goes up and out | — | `ItStillLiftsBesideAnIdlePart` |

## 6. Open questions

None.

## Package source binding

**Package:** airlift.
**Named identity:** [EL-108](../invest/named-elements.md#element-108).
**Acceptance:** [element-108](../requirements.md#element-108), [sequence-task-661](../requirements.md#sequence-task-661).
**Decision:** [S480](../invest/scope-corrections.md#s480).
**Mode records:** Configuration=Adjustable.

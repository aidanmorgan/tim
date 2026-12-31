# EL-107 · Spiral gravity-delay tube — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-107). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-107 · Spiral gravity-delay tube · Mechanical. The player sees "Spiral tube" |
| Requirement anchor | [element-107](../requirements.md#element-107) (`sequence-task-660`); scope index [todo-248](../requirements.md#todo-248) |
| Owner | [S380](../invest/scope-corrections.md#s380); slice `named-el-107` |
| Disposition | Single element. The straight pipe and the bends carry a ball on; this one makes it late |
| Package | id `spiral_pipe`, directory `elements/SpiralPipe/` (solver code already uses the word "tube", which the package isolation guard refuses in an id) |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`, `ISnapSocketElement`. One static body, no joint, port, parameter or store.
- **Tube.** Two full turns of a clear tube, centreline 1.1 m, inner radius 0.65 m, outer radius 0.7 m, so 3.6 m across. It is four half turns of a torus, each tilted so that it falls 0.8 m and meets the next one level, with a short stub and a collar at each mouth. The mouths are 3.2 m apart in height, one directly above the other, and both open on the front side (+Z).
- **Collider.** The walls are true hollow shapes, so a ball rolls inside them. The coils are drawn as one clear tube with a cream collar at each mouth.
- **Material.** Restitution 0.15, friction 0.3, rolling resistance 0: the pipes' own.
- **Snap sockets.** `start` and `end`, joinable to any tube mouth within 0.45 m and 20°, as the straight pipe's.
- **Palette.** Motion, order 118. **Icon:** a tube coiled down two turns.

### Behaviour and numbers

Time from one mouth to the other, entering at about 0.9 m/s:

| Ball | Time |
| --- | --- |
| Cannonball | 6.0 s |
| Pool ball | 6.1 s |
| Bowling ball, Basketball | 6.3 s |
| 0.78 m, 6 kg | 5.5 s |
| 1.2 m, 1 kg | 4.9 s |

- The same drop in free fall takes 0.81 s.
- A ball that enters at 2.8 m/s is through in 5.3 s. Balls leave at 3.6 to 4.4 m/s.
- A ball let go at rest in the upper mouth still comes out below: no part of the tube is level.
- A ball 1.4 m across stays outside. The description gives 1.2 m as the limit.
- A slow ball cannot climb a step: it rests against the mouth's lip when a Ramp ends a few centimetres below it.

**Decisions.** The coil is no wider than 3.6 m, so that the game finds it a place beside a Wall, a bend or another coil: it looks at most 2.5 m aside. Turns, pitch and handedness are fixed: colliders are baked from the scene, and no lesson needs them to vary. The draft expected a slow ball to stop inside; the delivered slope never lets one, which plays better. The seven lowest chords of the drawn coil are rolled about their own axis by four of their 64 sides: the picture is the same, but the game measures a part's artwork by the box of each mesh, and those boxes otherwise reached 0.13 m into the bench ([deferred work](../../../_bmad-output/implementation-artifacts/deferred-work.md#artwork-bounds-too-large)).

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Hollow torus and tube colliders with a ball inside | present | `SpiralPipeTests.EveryBallTakesTheLongWayDown` |
| Joinable tube mouths | present | `PipesJoinBothMouths` |

Nothing is missing. **Conformance:** declaration data only; contact, friction and gravity. The delay is the length of the way down; nothing times a ball. One static body with eight hollow colliders; no element code, callback or engine branch.

## 4. Sources

[element-107](../requirements.md#element-107): "Long physical descent delays arrival through travel distance and contact"; "Changing speed changes transit time; no precise hidden timer". Campaign: level 28b, reuse in chapters 12 and 14 to 15. No legacy spiral exists.

## 5. Acceptance

A ball is through when it leaves the lower mouth inside the bore's circle, to 2 cm. Stall guard 30 s.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A4 | Balls from 0.4 to 1.2 m across and 0.4 to 6 kg roll in at the top and come out at the bottom, at least three times later than the 0.81 s drop | — | `SpiralPipeTests.EveryBallTakesTheLongWayDown` |
| A2 | A ball that comes in faster is through sooner | — | `AFasterBallIsThroughSooner` |
| A3 | A ball at rest in the upper mouth comes out below | — | `ABallAtRestInTheMouthRollsDown` |
| A4b | A ball wider than the bore stays outside | — | `ATooLargeBallStaysOutside` |
| A5 | Clear pipes joined to both mouths carry a ball in and on | — | `PipesJoinBothMouths` |
| A6 | Reset takes the ball out of the tube, and the saved machine runs it again | — | `ResetAndASaveRepeatTheRun` |
| A7 | Every drawn wall is solid | — | `VisibleSolidColliderTests` row |
| A8 | It can be stood on the bench: its lowest drawn point is on the bench top | — | `PalettePlacementTests.EveryPartCanBeStoodOnTheBench`, `EveryPartStandsWhereThePlayerPoints` |

## 6. Open questions

None.

## Package source binding

**Package:** spiral_pipe.
**Named identity:** [EL-107](../invest/named-elements.md#element-107).
**Acceptance:** [element-107](../requirements.md#element-107), [sequence-task-660](../requirements.md#sequence-task-660).
**Decision:** [S380](../invest/scope-corrections.md#s380).
**Mode records:** Configuration=Fixed.

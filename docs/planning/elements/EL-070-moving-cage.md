# EL-070 · Moving cage — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-070). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-070 · Moving cage · Mechanical. The player sees "Cage" |
| Requirement anchor | [element-070](../requirements.md#element-070) (`sequence-task-623`); scope index [todo-192](../requirements.md#todo-192) |
| Owner | [S370](../invest/scope-corrections.md#s370); slice `named-el-070` |
| Disposition | Single element. The [Hanging bucket](EL-069-moving-bucket.md) takes a ball in from above and loses it when it tips; the cage keeps its ball however it swings, sorts by size and lets the ball go only at the gate |
| Package | id `moving_cage`, directory `elements/MovingCage/` |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`.
- **Body.** One dynamic body of 2.5 kg: floor, roof, four posts, nine bars, two guides, a gate of two rails and three bars at the front, a thick rail across the back, and a ring on the roof. The gaps between bars are 0.25 m wide. The centre of mass lies in the middle, because the back rail balances the shut gate.
- **Material.** Restitution 0.2, friction 0.4, bounce threshold 0.1.
- **Port.** `Tie` "Rope" at the ring takes a rope.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `door_opening`, "Gate opening" | Real, m | 0 to 0.9 | 0 | Set while building. At 0.9 every delivered ball that fits the cage rolls out under the gate |

- **Palette.** Motion, order 109. **Icon:** a barred box with a ring.
- **Art.** Pale steel bars, navy floor and roof, ochre gate, gold ring. Every drawn solid has its collider, and the gate's move with it.

**Decision.** The gate is set while building. A gate that opens in a Run would need a second body on a rail and a signal wire to a part that hangs on a rope.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Colliders of a dynamic body placed by a parameter | present | `MovingCageTests.ARaisedGateLetsTheBallOut` |
| A ball kept by bars of a moving body | present | `TheBallInsideWeighsOnTheRope` |

Nothing is missing. **Conformance:** declaration data only; contact and rope laws. No element code, callback or engine branch.

## 4. Sources

[element-070](../requirements.md#element-070): "Rigid barred enclosure carries cargo through a declared closable opening"; "An open door allows escape through actual geometry".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| C1, C8 | With a Basketball inside the cage outweighs a 3 kg Weight and carries the ball down | Empty it goes up. Twice over a Reset and after a load | `MovingCageTests.TheBallInsideWeighsOnTheRope` |
| C2 | On a slope the ball rolls out under the raised gate | It stays when the gate is shut or not far enough open | `ARaisedGateLetsTheBallOut` |
| C3 | A ball thinner than the gap falls out between two bars | A thicker one stays | `OnlyBallsThinnerThanTheGapSlipOut` |
| C4 | A ball that rolls against the bars stops outside | The same ball rolls in at the open gate | `OnlyTheGateLetsABallIn` |
| C5 | Hung by its ring it hangs level | Gate shut and raised | `ItHangsLevel` |
| C6 | Every drawn solid is solid, and the mass data are its solids' own | — | `VisibleSolidColliderTests` and `CompoundInertiaTests` rows |
| C7, C9 | An opening outside its range and a wire on the ring are refused | — | `WrongSettingsAndConnectionsAreRefused` |
| C10 | A Hook in its ring lifts it | A hook that misses lifts nothing | `LoadHookTests.WhatItReachesUnderRisesWithIt` |
| C11 | It keeps its ball when it, or the Weight on the other side, meets the bench and the rope stops short | Up and down, gate shut and raised | `ItKeepsItsBallWhenItStopsShort` |

## 6. Open questions

None.

## Package source binding

**Package:** moving_cage.
**Named identity:** [EL-070](../invest/named-elements.md#element-070).
**Acceptance:** [element-070](../requirements.md#element-070), [sequence-task-623](../requirements.md#sequence-task-623).
**Decision:** [S370](../invest/scope-corrections.md#s370).
**Mode records:** Configuration=Adjustable.

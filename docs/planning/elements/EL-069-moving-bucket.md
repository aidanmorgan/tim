# EL-069 · Moving bucket — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-069). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-069 · Moving bucket · Mechanical. The player sees "Hanging bucket" |
| Requirement anchor | [element-069](../requirements.md#element-069) (`sequence-task-622`); scope index [todo-192](../requirements.md#todo-192) |
| Owner | [S369](../invest/scope-corrections.md#s369); slice `named-el-069` |
| Disposition | Single element. The [Receiver](CAT-004-basket.md) stands still and counts balls; the bucket hangs from a rope, moves with what it holds and senses nothing |
| Package | id `hanging_bucket`, directory `elements/MovingBucket/` |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`.
- **Body.** One dynamic body of 1.5 kg: a floor, a shell that widens towards the rim, a rolled rim, a handle of six bars over it and a tie lug at the foot of the front. The mass data are those of the solids at one density.
- **Material.** Restitution 0.2, friction 0.5, rolling resistance 0.03, bounce threshold 0.1.
- **Ports.** `Tie` "Handle rope" at the top of the handle and `TipTie` "Tipping rope" at the lug. Both take a rope.
- **Parameters.** None.
- **Palette.** Motion, order 108. **Icon:** a pail with its handle.
- **Art.** Coral shell, seen from inside too, navy floor, ochre rim, slate handle, gold lug. Every drawn solid has its collider.

**Decision.** The handle is rigid. A hinged one would let the pail swing under it; the rope already does that.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A ball resting in a moving hollow body whose load reaches the rope | present | `MovingBucketTests.OnlyWhatDropsInWeighsOnTheRope` |
| Two ropes on one body that turn it | present | `ARopeAtItsFootTipsItOut` |

Nothing is missing. **Conformance:** declaration data only; contact and rope laws. No element code, callback or engine branch.

## 4. Sources

[element-069](../requirements.md#element-069): "Rigid open container carries captured physical cargo with its mass"; "Tipping spills through the real opening; a missed object is not captured".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| K1, K3, K8 | A Bowling ball that drops in makes the bucket heavier than a 3 kg Weight and rides down in it | A Tennis ball is too light and the bucket goes up; a ball that misses the rim changes nothing. Twice over a Reset and after a load | `MovingBucketTests.OnlyWhatDropsInWeighsOnTheRope` |
| K2 | A rope from its foot turns it over on the way down, and the ball falls out at the top | Without that rope it comes down upright with the ball in it | `ARopeAtItsFootTipsItOut` |
| K4 | The rim lets in each delivered ball beside the handle | A ball 1.6 m across lies on top | `OnlyABallThatFitsGoesIn` |
| K5 | Hung by its handle it hangs straight and comes to rest | — | `ItHangsUpright` |
| K6 | It stands still on its base, and comes to rest on its side | — | `ItComesToRestOnTheBench` |
| K7 | Every drawn solid is solid, and the mass data are its solids' own | — | `VisibleSolidColliderTests` and `CompoundInertiaTests` rows |
| K9 | A wire on either socket is refused | — | `ItsSocketsTakeOnlyARope` |
| K10 | A Hook under its handle lifts it | A hook that misses lifts nothing | `LoadHookTests.WhatItReachesUnderRisesWithIt` |
| K11 | It keeps its ball when it, or the Weight on the other side, meets the bench and the rope stops short | A Tennis ball and a Bowling ball; up, against 3 to 8 kg, and down | `ItKeepsItsBallWhenItStopsShort` |

## 6. Open questions

None.

## Package source binding

**Package:** hanging_bucket.
**Named identity:** [EL-069](../invest/named-elements.md#element-069).
**Acceptance:** [element-069](../requirements.md#element-069), [sequence-task-622](../requirements.md#sequence-task-622).
**Decision:** [S369](../invest/scope-corrections.md#s369).
**Mode records:** Configuration=Fixed.

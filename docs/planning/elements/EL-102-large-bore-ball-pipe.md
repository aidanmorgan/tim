# EL-102 · Large-bore ball pipe — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-102). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-102 · Large-bore ball pipe · Specialist. The player sees "Large clear pipe" |
| Requirement anchor | [element-102](../requirements.md#element-102) (`sequence-task-655`); scope index [todo-227](../requirements.md#todo-227) |
| Owner | [S362](../invest/scope-corrections.md#s362); slice `named-el-102` |
| Disposition | Single element. It extends the [Clear pipe](CAT-048-pipe.md): balls can be made larger than the Clear pipe's 1.3 m bore, and only this pipe carries them |
| Package | id `pipe_large`, directory `elements/PipeLarge/` |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`, `ISnapSocketElement`. One static body.
- **Shape.** The Clear pipe with every radius 1.0 / 0.65 times as large: a clear shell of bore radius 1 m along X and a collar at each end. Each mouth lies 0.14 m beyond its collar.
- **Mouths.** Both join, within 0.45 m and 20°, a mouth of the same bore and no other.
- **Material.** The Clear pipe's: restitution 0.15, friction 0.3.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `length`, "Length" | Real, m | 2 to 8 | 3.6 | As long as it is wide, to the bench's useful length. A drag on the ends sets it too |

- **Palette.** Motion, order 112. **Icon:** a wide pipe with a large ball in it.
- **Art.** Clear blue shell with navy collars, so that it is told apart from the Clear pipe at a glance.

**Decision.** There is no large bend and no reducer. A mouth of another bore is refused, because the step at such a joint would catch balls.

## 3. Engine capabilities

Hollow tube colliders that follow a setting, and mouths that join by bore: present, as in the Clear pipe. Nothing is missing. **Conformance:** declaration data only. No element code, callback or engine branch.

## 4. Sources

[element-102](../requirements.md#element-102): "Scaled physical bore supports correspondingly larger cargo"; "Too-large cargo remains blocked; size is validated rather than guessed from art". Campaign: level 24a *Bore Necessities*, practice 30, reuse 141.

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1–A3 | A ball 1.6 m across falls through the upright pipe | It lies on top of the Clear pipe; one 2.2 m across lies on top of the large pipe; a Basketball falls through both | `PipeLargeTests.OnlyABallNarrowerThanTheBoreGoesIn` |
| A4 | Balls roll out of a pipe that slopes 10° | Three sizes at the shortest, default and greatest length | `BallsRollOutAtEveryLength` |
| A5 | A ball 1.6 m across crosses the joint of two pipes | Again after a Reset and a load | `ABigBallCrossesTheJointOfTwoPipes` |
| A6 | A large pipe joins a large pipe | It joins no Clear pipe, bend or Funnel | `TubeMouthSnapTests.ALargePipeJoinsOnlyALargePipe` |
| A7 | A length outside its range is refused | — | `WrongLengthsAreRefused` |
| A8 | Every drawn solid is solid | — | `VisibleSolidColliderTests` row |

## 6. Open questions

None.

## Package source binding

**Package:** pipe_large.
**Named identity:** [EL-102](../invest/named-elements.md#element-102).
**Acceptance:** [element-102](../requirements.md#element-102), [sequence-task-655](../requirements.md#sequence-task-655).
**Decision:** [S362](../invest/scope-corrections.md#s362).
**Mode records:** Configuration=Adjustable.

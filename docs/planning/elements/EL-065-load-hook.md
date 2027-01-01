# EL-065 · Load hook — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-065). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-065 · Load hook · Mechanical. The player sees "Hook" |
| Requirement anchor | [element-065](../requirements.md#element-065) (`sequence-task-618`); scope index [todo-193](../requirements.md#todo-193) |
| Owner | [S333](../invest/scope-corrections.md#s333); slice `named-el-065` |
| Disposition | Single element. A rope is tied to its load; the hook holds by contact alone, so a load that it misses stays, and one that is flung up can come off. A load that is set down stands by itself, but the hook stays in its ring |
| Package | id `hook`, directory `elements/LoadHook/` |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`.
- **Body.** One dynamic body of 0.3 kg: swivel, neck, shank, a bowl of six blocks and a tip. The open side is +X. The mass data are those of the solids at one density.
- **Material.** Restitution 0.1, friction 0.6, bounce threshold 0.1.
- **Port.** `Tie` "Rope" at the swivel takes a rope.
- **Parameters.** None.
- **Palette.** Motion, order 106. **Icon:** a crane hook.
- **Art.** Navy hook with a coral tip, gold swivel. Every drawn solid has its collider.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A body carried in the bowl of another through a ring or under a bar | present | `LoadHookTests.WhatItReachesUnderRisesWithIt` |

Nothing is missing. **Conformance:** declaration data only; contact and rope laws. The hook knows no part that it lifts. No element code, callback or engine branch.

## 4. Sources

[element-065](../requirements.md#element-065): "Attachable hook transmits load through actual supported engagement"; "Unengaged hook cannot carry a remote body".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| H1, H7, H8 | A Weight, a Hanging bucket and a Cage that the hook reaches under rise with it and stay in its bowl | Weights of 0.25, 1 and 4 kg. Twice over a Reset and after a load | `LoadHookTests.WhatItReachesUnderRisesWithIt` |
| H2 | A Weight whose ring the hook passes by stays where it stands | H1 | `AHookThatMissesLiftsNothing` |
| H3, H6 | A load heavier than the Weight on the other side stays down, and so does one under a slack hook | H1 | `ALoadThatIsTooHeavyStaysDown` |
| H4, H5 | Every drawn solid is solid, and the mass data are its solids' own | — | `VisibleSolidColliderTests` and `CompoundInertiaTests` rows |
| H9 | A wire on its socket is refused | — | `ItsSocketTakesOnlyARope` |
| H10 | The load stays on the hook when the lift stops short, with a Weight up to twice as heavy as the load on the other side | A Weight, a Hanging bucket and a Cage | `ALiftThatStopsShortKeepsItsLoad` |
| H11 | A load that the hook sets down on a Conveyor stands there by itself. The hook stays in its ring, so the running belt carries both away | The belt first stands, then runs | `ALoadThatIsSetDownStaysOnTheHook` |

A much heavier Weight stops so hard that it can fling the load off the open hook: 1 kg against 4 kg came off, 1 kg against 8 kg was caught again. The description says so, and no row claims either.

## 6. Open questions

None.

## Package source binding

**Package:** hook.
**Named identity:** [EL-065](../invest/named-elements.md#element-065).
**Acceptance:** [element-065](../requirements.md#element-065), [sequence-task-618](../requirements.md#sequence-task-618).
**Decision:** [S333](../invest/scope-corrections.md#s333).
**Mode records:** Configuration=Fixed.

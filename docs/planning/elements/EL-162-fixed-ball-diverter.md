# EL-162 · Fixed ball diverter — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-162). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-162 · Fixed ball diverter · Mechanical. The player sees "Ball diverter" |
| Requirement anchor | [element-162](../requirements.md#element-162) (`sequence-task-715`); scope index [todo-246](../requirements.md#todo-246) |
| Owner | [S373](../invest/scope-corrections.md#s373); slice `named-el-162` |
| Disposition | Single element, first of the diverters. Not a duplicate of [EL-163](EL-163-powered-ball-diverter.md) (a motor swings its blade) or [EL-164](EL-164-alternating-ball-diverter.md) (the balls change it) |
| Package | id `ball_diverter`, directory `elements/BallDiverter/` (solver code already uses the word "fixed", which the package isolation guard refuses in an id) |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`. One static body, no joint, port or store.
- **Tray.** An inlet 1.12 m wide that opens into two parallel lanes with a divider between them. The tray falls 8° along +X, so a ball that is only put down rolls through. Walls stand 0.45 to 0.53 m high. Two legs with feet carry it. The gold lane is in front (+Z), the blue lane behind.
- **Wedge.** Two panels 0.87 × 0.4 × 0.06 m that meet at a round post, 0.13 m thick, towards the inlet, on a stem that hangs from a shoe on a beam across the tray. The post closes the gap between the panels' square ends. It stands 2 cm to the front of the wedge's middle, because a ball on the exact line of a round nose balances against it, and players place parts on a grid. The `position` parameter moves these five colliders and their art together.
- **Material.** Restitution 0.1, friction 0, rolling resistance 0: as polished as the other diverters, so that nothing lodges against the wedge.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `position`, "Wedge position" | Real, m | −0.5 to 0.5 | −0.5 | At either end one lane is shut and the other is open for the largest ball offered. −0.5 leaves the gold lane open |

- **Palette.** Motion, order 113.
- **Art.** Slate tray and walls, so that they stand out from the pale bench, navy legs and beam, ochre wedge; a gold and a blue stripe printed on the lane floors. Every drawn solid has its own collider.
- **Icon.** A forked tray with a wedge at the fork. It differs from EL-163 by having no motor or sockets.

### Behaviour and numbers

- At either end every ball leaves by the open lane at about 1.9 to 2.0 m/s when it was let go on the tray, and at up to 3.2 m/s from a fast ramp.
- In the middle two narrow ways are left: a Pool ball goes by on the side where it meets the wedge, one on the exact middle of the inlet goes by on the blue side, and a Basketball stops against it.
- At ±0.25 m a Basketball and a 0.78 m ball stop and smaller balls pass. The description names both ends of the setting and says that large balls stop in between.
- With the wedge at an end, a ball 0.88 m across takes the open lane and one of 0.90 m stops. The description promises 0.85 m. Two Basketballs, Cannonballs or Bowling balls that arrive side by side stay in the inlet, so it also says "one behind another".

**Decisions.** The lane choice is a distance and not a list, because a collider binding accepts real parameters only. The tray has its own fall, which the draft lacked: on a level tray a slow ball would lie at the wedge. A drafted lane width of 1.2 m became about 1 m, which still takes a ball 0.85 m across and keeps the part small.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Colliders whose offset follows a parameter, with their art | present | `BallDiverterTests.EveryBallTakesTheOpenLane` |
| Contact of balls with static boxes | present | the same |

Nothing is missing. **Conformance:** declaration data only. A ball is routed because a face is in its way; no rule assigns a lane, and there is no element code, callback or engine branch. One static body, no joint, sensor or store.

## 4. Sources

[element-162](../requirements.md#element-162): "Player-set blade routes actual balls into one chosen branch"; "Wrong branch remains unavailable without physical leakage". Campaign: level 26a, reuse in chapters 5, 12 and 14 to 15. No legacy diverter exists.

## 5. Acceptance

Stall guards are 12 s or less. A ball has taken a lane when it leaves the tray's low end on that lane's side.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A2 | Smallest, largest, light and heavy balls, each let go slowly or rolling in fast, all leave by the open lane | Both ends of the setting | `BallDiverterTests.EveryBallTakesTheOpenLane` |
| A3 | Three Cannonballs that come down together all leave by the open lane | — | `ACrowdLeavesByTheOpenLane` |
| A4 | In the middle a Pool ball passes on the side where it meets the wedge and a Basketball stops | Both sides and the exact middle | `InTheMiddleOnlySmallBallsPass` |
| A5 | Reset and a save keep the wedge where it was set; ±0.51 m is refused | — | `ResetAndASaveKeepTheWedge` |
| A6 | The stripes are printed flat, and every drawn solid is solid | — | `TheMarkingsArePrinted`; `VisibleSolidColliderTests` row |

## 6. Open questions

None. Deferred: a typed lane choice, if a collider binding ever accepts one.

## Package source binding

**Package:** ball_diverter.
**Named identity:** [EL-162](../invest/named-elements.md#element-162).
**Acceptance:** [element-162](../requirements.md#element-162), [sequence-task-715](../requirements.md#sequence-task-715).
**Decision:** [S373](../invest/scope-corrections.md#s373).
**Mode records:** Configuration=Adjustable.

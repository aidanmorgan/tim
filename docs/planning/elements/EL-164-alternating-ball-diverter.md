# EL-164 · Alternating ball diverter — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-164). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-164 · Alternating ball diverter · Mechanical. The player sees "Alternating diverter" |
| Requirement anchor | [element-164](../requirements.md#element-164) (`sequence-task-717`); scope index [todo-246](../requirements.md#todo-246) |
| Owner | [S375](../invest/scope-corrections.md#s375); slice `named-el-164` |
| Disposition | Single element. Unlike [EL-163](EL-163-powered-ball-diverter.md) it has no command sockets: each ball that passes asks for the other lane |
| Package | id `diverter_alternating`, directory `elements/DiverterAlternating/` |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `IHingeElement`, `IMechanicalTransmissionElement`, `ISupplyElement`, `ISignalElement`, `ISceneGeometryElement`.
- **Tray, bar, blade, gear and materials.** Those of [EL-163](EL-163-powered-ball-diverter.md#2-declaration), with the same masses and the same 45 W drive.
- **Two openings.** One across each lane beside the blade's post, 1 m square, where a ball has left the blade behind. A ball counts once, going down, and again only after it has been clear of the opening. They are drawn as dotted lines on the floor.
- **Memory.** A ball in the gold lane sets it and a ball in the blue lane clears it. Set, it asks for the blue lane; clear, for the gold one. "Not set" is an exclusive-or with the supply, since a supply logic node needs two inputs.
- **Port.** `PowerIn` "Power in", electrical. **Parameters.** None.
- **Presentation.** Bar and blade follow their bodies; the lamp on the gearbox is slate at rest and blue while the motor drives the blade, also when a ball holds it.
- **Drum.** A round coral drum, 0.46 m across and 0.18 m high, stands on the gearbox, and its lid is printed half gold and half blue, each colour on its lane's side. It tells this part from the Powered diverter. It is solid and belongs to the static tray, so it adds no moving mass. Its underside is 0.90 m above the lanes' floor, and the largest ball that fits reaches 0.80 m.
- **Palette.** Motion, order 116. **Icon:** the forked tray with a round disc at the fork, half blue and half gold.

### Behaviour and numbers

- The gold lane comes first. Cannonballs from a Reload shuttle, about 3 s apart, take gold, blue, gold.
- **Following.** The swing takes 1.35 s. How far behind a ball must be depends on its speed. On a 5° Ramp a Cannonball or a Pool ball up to 1.3 m behind the first shares its lane, and one 1.4 m or more behind takes the other. On a 12° Ramp balls 2 m behind still share it.
- **Limit: a close follower can be knocked back.** On the same 5° Ramp the swinging blade threw a Basketball 0.9 m behind the first back to 0.2 m from the inlet's open end; it then took the other lane. No ball left the inlet, but one that comes slowly and has no Ramp behind it can, as at EL-163. The description says both.
- **Limit: size.** A ball 0.82 m across takes its lane and one of 0.86 m stops between blade and wall. The description promises 0.80 m. Two Basketballs, Cannonballs or Bowling balls that arrive side by side stay at the inlet's mouth, 0.96 m wide, so it also says "one behind another".
- **Limit: lamp.** It stays blue while the motor pushes against a ball, because the ball touches the blade and not the driven bar ([deferred work](../../../_bmad-output/implementation-artifacts/deferred-work.md#drive-blocked-through-a-joined-body)). The description says so.
- A ball that lies in its lane asks for one swing only, however long it lies there.
- Without power every ball takes the lane that stands open.

**Decisions.** The drafted exit hoops became dotted lines: nothing for a large ball to catch on, and a player still sees where a ball counts. The blade asks for the next lane when the ball has passed the post, not at the exit, so that balls may follow sooner. The counting test uses two balls for the gold lane and one for the blue, not three each, because a Run holds that many shuttle strokes with a margin.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Everything EL-163 uses | present | `DiverterPoweredTests` |
| Passage openings on the static body, with a direction and rearming | present | `DiverterAlternatingTests.ABallParkedInItsLaneAsksForOneSwing` |
| A memory that switches a supply contact inside one part | present | `BallsTakeTheLanesInTurn` |

Nothing is missing. **Conformance:** declaration data only. The turn-taking is a declared memory that two passages write; no element code, callback or engine branch. Three bodies (two moving), one slider, one hinge, one transmission, two passages, one memory.

## 4. Sources

[element-164](../requirements.md#element-164): "Observed completed passage requests the next supplied blade position"; "Held arrival signal cannot alternate repeatedly without new passages". [todo-319](../requirements.md#todo-319) asks for counted arrivals (row A5). Campaign: level 27, reuse in chapters 5, 12 and 14 to 15. No legacy diverter exists.

## 5. Acceptance

Angles are read to 1°; stall guards are 12 s or less.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A3 | Three balls from a Reload shuttle take the gold, the blue and the gold lane | Without power all three take the gold one | `DiverterAlternatingTests.BallsTakeTheLanesInTurn` |
| A2 | A ball parked in its lane asks for one swing | — | `ABallParkedInItsLaneAsksForOneSwing` |
| A4 | A Cannonball that follows closely meets a solid blade; 0.7 m behind it shares the gold lane, 1.6 m behind it takes the blue one | At 1.1 m either lane is right | `ABallThatFollowsCloselyMeetsASolidBlade` |
| A4c | Two balls 0.80 m across take the gold and the blue lane and pass clear under the drum | — | `TheLargestBallsPassUnderTheDrum` |
| A4b | Parked, the blade's end stands behind the line of the inlet's walls, so no ball can rest against it | — | `TheParkedBladeLeavesTheInletClear` |
| A5 | A detector and Counter behind each lane start a Motor after two gold balls and one blue | Not after two balls | `TwoCountersWaitForTheirShares` |
| A6 | Reset puts the gold lane first again with nothing remembered; the saved machine repeats it | — | `ResetAndASaveStartWithTheGoldLane` |
| A7 | A signal cannot power it | — | `ASignalIsRefusedAtThePowerSocket` |
| A8 | The bar's joint is the authored one | — | `ItsSliderIsTheAuthoredOne` |
| A9 | Markings are printed flat, and every drawn solid is solid | — | `TheMarkingsArePrinted`; `VisibleSolidColliderTests` row |

## 6. Open questions

None.

## Package source binding

**Package:** diverter_alternating.
**Named identity:** [EL-164](../invest/named-elements.md#element-164).
**Acceptance:** [element-164](../requirements.md#element-164), [sequence-task-717](../requirements.md#sequence-task-717).
**Decision:** [S375](../invest/scope-corrections.md#s375).
**Mode records:** Configuration=Fixed.

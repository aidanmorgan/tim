# EL-097 · Pool cue — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-097). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-097 · Pool cue · Specialist |
| Requirement anchor | [element-097](../requirements.md#element-097) (`sequence-task-650`); scope index [todo-227](../requirements.md#todo-227) |
| Owner | [S667](../invest/scope-corrections.md#s667); slice `named-el-097` |
| Disposition | Single element. The [Linear pusher](CAT-039-linear_pusher.md) shoves with a broad head; the [Boxing glove](EL-237-boxing-glove.md) punches on a signal; the cue strikes one ball with a narrow tip, along the way it is aimed |
| Package | id `pool_cue`, directory `elements/PoolCue/` |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `ISupplyElement`, `ISceneGeometryElement`.
- **Rest (body 0, static).** A base 2.1 × 0.1 × 0.46 m, a housing round the butt with a cheek on each side and a lid, and a fork under the shaft.
- **Cue (body 1, slider).** A round butt 0.6 m long and 0.17 m thick and a shaft 1 m long and 0.125 m thick, 0.5 kg of one density, with the centre of mass and inertia of those two cylinders. Its tip stands 0.8 m ahead of the part's middle, 0.2 m above the bench: the height of a Pool ball's centre.
- **Slider.** 0.6 m along +X. Drive: 30 N, `speed`, stopping acceleration 30 m/s², at most 120 W, `Directional`, `SelfLock`.
- **Ports.** Three electrical inputs 0.95 m apart along the front, from the back to the tip: `PowerIn` "Power in", `ReturnIn` "Draw back", `StrikeIn` "Strike". Nearer ones are easily mistaken for one another on the page.
- **Material.** Tip restitution 0.7, friction 0.5.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `speed`, "Strike speed" | Real, m/s | 1 to 4 | 3 | 30 N at 4 m/s is 120 W, all that an ordinary Battery gives |

- **Presentation.** The cue follows its body. The lamp on the housing is slate at rest, blue while the cue moves, gold while something stops it or both commands are given.
- **Palette.** Power, order 311. **Icon:** a tapered cue pointing at a ball.
- **Art.** Ochre shaft, navy butt with a gold ring, cream ferrule, blue chalked tip; navy base and fork, coral housing. Rings, ferrule, tip and lamp are printed; every other drawn solid has its collider.

### Behaviour and numbers

One ordinary Battery, ball at rest on the bench 0.3 m ahead of the tip:

| Speed setting | Pool ball | Cannonball |
| --- | --- | --- |
| 1 m/s | 1.04 m/s | 1.0 m/s |
| 3 m/s | 2.78 m/s | — |
| 4 m/s | 3.69 m/s | 1.04 m/s |

- A Bowling ball leaves at 1.0 m/s. A shot at the default costs 4.5 J.
- A Cannonball that already touches the tip is pushed off at 1.0 m/s at the lowest setting and 1.5 m/s at the highest.
- The tip reaches 0.6 m forward, and the description says so. Cut in the middle of a stroke the cue stops where it is, and finishes when the power is back.
- A ball 0.35 m to the side is missed and does not move. One 0.15 m to the side is struck away sideways.

**Decisions.** The cue is powered straight from its supply and stores nothing. It aims where the part points. Strike and return are two sockets, as the pusher's; the player turns the part to aim. The stick is round and tapered, not the drafted box, because the real one is.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Supplied slider with two commands and self-lock | present | `PoolCueTests.ItStrikesTheBallOnCommand` |
| A finite strike paid from the source | present | `AShotCostsOneStroke` |

Nothing is missing. **Conformance:** declaration data only; prismatic drive, supply and contact laws. A miss is geometry: no contact, no push. No element code, callback or engine branch. Two bodies (one moving), one slider, no sensor or store.

## 4. Sources

[element-097](../requirements.md#element-097): "Contact actuator delivers bounded work to an actual ball"; "A miss cannot move its target". Campaign: level 44a *On Cue*, practice 49, reuse 141.

## 5. Acceptance

Balls lie at rest on the bench; stall guards are 3 s.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A3 | With Power in and Strike the cue drives a Pool ball away | Without either one, or with both commands, neither the cue nor the ball moves | `PoolCueTests.ItStrikesTheBallOnCommand` |
| A2 | A ball 0.35 m to the side stays | One 0.15 m to the side is struck away sideways | `ABallBesideTheTipIsMissed` |
| A4 | A shot costs at most 18 J (30 N over 0.6 m), and nothing once the cue stands out | — | `AShotCostsOneStroke` |
| A5 | The highest speed sends a Pool ball off at least twice as fast as the lowest | — | `AFasterCueHitsHarder` |
| A6 | A Bowling ball and a Cannonball go too, also when the ball touches the tip | Lowest and highest speed | `HeavyBallsGoToo` |
| A7 | A Wall stops the cue at its face with the lamp on; drawn back, it returns home | — | `AWallStopsTheCueAndItDrawsBack` |
| A8, A9 | A speed outside 1 to 4 m/s and a signal at Strike are refused | — | `WrongConnectionsAndSettingsAreRefused` |
| A10 | Reset draws the cue back and puts the ball in front of it; the saved machine shoots again | — | `ResetAndASaveRepeatTheShot` |
| A11 | The cue's joint is the authored one | — | `ItsSliderIsTheAuthoredOne` |
| A12 | Markings are printed flat, and every drawn solid is solid | — | `TheMarkingsArePrinted`; `VisibleSolidColliderTests` row |

## 6. Open questions

None.

## Package source binding

**Package:** pool_cue.
**Named identity:** [EL-097](../invest/named-elements.md#element-097).
**Acceptance:** [element-097](../requirements.md#element-097), [sequence-task-650](../requirements.md#sequence-task-650).
**Decision:** [S667](../invest/scope-corrections.md#s667).
**Mode records:** Configuration=Adjustable.

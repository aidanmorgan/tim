# EL-062 · Docking ferry — named-identity spec

**Current delivery (31 December 2026):** built in element batch 4, contract `_bmad-output/implementation-artifacts/spec-element-batch-4.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-062). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-062 · Docking ferry · Mechanical |
| Requirement anchor | [element-062](../requirements.md#element-062) (`sequence-task-615`); scope index [todo-320](../requirements.md#todo-320) |
| Owner | [S372](../invest/scope-corrections.md#s372); slice `named-el-062` |
| Disposition | Its own part, the level sibling of [EL-220 Docking lift](EL-220-docking-lift.md). A Conveyor carries whatever lies on it without a break; the ferry takes one load at a time and lets go only at its far dock |
| Package | id `docking_ferry`, directory `elements/DockingFerry/` |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `ISupplyElement`, `ISignalElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`.
- **Track (body 0, static).** A high near dock, two rails 0.68 m apart, a low far dock. Between the rails there is nothing, so a ball that comes without the deck falls through to the bench.
- **Deck (body 1, slider).** 1.5 kg. A floor of 1 × 1 m that slopes back by 8° to a lip 0.22 m above it, with two sides 0.2 m high. The front is open. While the deck stands or sets off, the slope keeps a ball at the lip; when the deck stops, the ball rolls on over the front onto the far dock.
- **Drive.** `Directional`, `SelfLock`, 6 m/s², 25 N, power bound force × speed.

| Parameter | Shown as | Range | Default |
| --- | --- | --- | --- |
| `travel` | Distance | 1.5–6 m | 1.6 m |
| `speed` | Speed | 2.5–4 m/s | 3 m/s |

| Port | Shown as | Kind |
| --- | --- | --- |
| `PowerIn` | Power in | Power input |
| `ForwardIn`, `ReturnIn` | Forward, Return | Power inputs, the commands |
| `NearDockOut`, `FarDockOut` | Power when back, Power when out | Supply outputs, on while the deck stands at that dock |

- **Presentation.** The deck follows its body. Rails and far dock grow and move with the distance setting, drawing and collider alike. The lamp is slate while the deck stands, cyan while it moves, ochre when something stops it.
- **Palette.** Power, order 313. **Icon:** a deck with a ball on two rails between a high and a low dock.

### Behaviour and numbers

- Power at Forward sends the deck out, power at Return brings it back; with both, neither, or no power it stays where it is with its load.
- 2.5 m/s is the slowest setting and 1.5 m the shortest way, because with less a ball does not climb the floor's slope to the open front. A gentler slope would let a ball from a lift, or a ball that another one hits, roll through over the open front; a lower lip would let the start throw a ball back over it.
- One ball up to 70 cm across, or two small balls, fit the deck. A ball between the rails can stop the deck on its way back. The part's text tells both.
- Nothing holds a ball to the deck; it is carried by contact.

**Decisions.** Acceleration and push are no settings: outside a narrow range the deck loses its ball, and a player could not see why.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A supplied slider on its side that locks without a command | present | `DockingFerryTests.WithoutPowerTheDeckStaysWhereItIs` |
| A moving floor that carries a rolling ball by contact | present | `ItCarriesABallAcrossAndLetsItRollOut` |
| Endpoint contacts that feed outputs | present | `ItsOutputsOpenGatesOnlyAtTheirOwnDock` |
| Collider sizes and places bound to a parameter | present | `ItCarriesABallAcrossAndLetsItRollOut` at 1.5, 1.6 and 6 m |

Nothing is missing. **Conformance:** declaration data only. No element code, callback or engine branch. Two bodies (one moving), one slider with one drive, two threshold nodes; no sensor or store.

## 4. Sources

[element-062](../requirements.md#element-062): "A constrained carrier physically transfers cargo between declared docks"; "Undocked loading interlock does not bypass actual support". Campaign: chapter 5 (levels 41–50), reuse 61–100, 111–120 and 136–150.

## 5. Acceptance

Stall guards are 30 s or less.

| Row | Given / Then | Control and boundary | Test in `DockingFerryTests` |
| --- | --- | --- | --- |
| F1 | With power at Forward the deck carries a ball to the far dock and the ball rolls out | Without power both stay; both ends of the settings; four kinds of ball | `ItCarriesABallAcrossAndLetsItRollOut` |
| F2 | A ball over the near dock's edge rolls onto a waiting deck and stays aboard | While the deck is away it falls between the rails | `ABallFromTheDockNeedsTheDeck` |
| F3 | Power cut on the way: the deck stays, and goes on when it returns | — | `WithoutPowerTheDeckStaysWhereItIs` |
| F4 | A Wall across the rails stops the deck, and the lamp says so | A Wall beside them does not | `AWallAcrossTheRailsStopsTheDeck` |
| F5 | With both commands or neither the deck stays | — | `BothCommandsOrNeitherHoldTheDeck` |
| F6 | A gate at each output is open only while the deck stands at that dock | Shut on the way and without power | `ItsOutputsOpenGatesOnlyAtTheirOwnDock` |
| F7 | A ball between the rails stops the deck on its way back | — | `ABallBetweenTheRailsStopsTheDeckOnItsWayBack` |
| F8 | Turned to another side of the bench it carries that way | — | `ATurnedFerryCarriesItsOwnWay` |
| F9 | A Docking lift whose top edge is 1 or 7 cm above the near dock loads it with two balls; both go across, and the ferry goes home and out again in a Run of thirty seconds | — | `ALiftLoadsItWithTwoBallsAndItTakesBothAcross` |
| F10 | Reset takes deck and ball home; a saved ferry keeps settings and cords and carries again | — | `ResetAndASaveKeepTheMachine` |
| F11 | Settings outside their range and wrong cords are refused | The ends of the ranges are accepted | `ValuesAndCordsItCannotTakeAreRefused` |

## 6. Open questions

None.

## Package source binding

**Package:** docking_ferry.
**Named identity:** [EL-062](../invest/named-elements.md#element-062).
**Acceptance:** [element-062](../requirements.md#element-062), [sequence-task-615](../requirements.md#sequence-task-615).
**Decision:** [S372](../invest/scope-corrections.md#s372).
**Mode records:** Configuration=Adjustable.

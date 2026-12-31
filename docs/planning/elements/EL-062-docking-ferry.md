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

- **Interfaces.** `ISliderElement`, `IHingeElement`, `ISupplyElement`, `ISignalElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`.
- **Track (body 0, static).** A high near dock, two rails, a low far dock. Between the rails there is nothing, so a ball that comes without the deck falls through to the bench. The rails end just before the far dock.
- **Deck (body 1, slider).** 1.5 kg. A floor of 1 × 1 m that slopes down by 8° to the gate at the front, a lip at the back and two sides. A ball rests against the gate, at the near dock and on the way.
- **Gate (body 2, hinge on the deck).** 0.35 kg, no spring and no drive. Two arms, 10 cm high, lie on the rails and hold it up. The rails end 108 mm before the hinge's place at the far dock: there the gate's own weight folds it down onto the dock, and the ball rolls out over it. On the way back the ends of the rails push against the arms and lift it again, 10 cm below its hinge. Something in its way tips it back by 5° until it leans on the deck's sides, so that the deck feels the hindrance.
- **Drive.** `Directional`, `SelfLock`, 1.2 m/s², 400 N, power bound force × speed. A Cannonball (6 kg) on the tip of the lowered gate, 26 cm from the hinge, needs up to 200 N at the ends of the rails; the motor has twice that.

| Parameter | Shown as | Range | Default |
| --- | --- | --- | --- |
| `travel` | Distance | 1.5–6 m | 1.6 m |
| `speed` | Speed | 0.5–3 m/s | 1.5 m/s |

| Port | Shown as | Kind |
| --- | --- | --- |
| `PowerIn` | Power in | Power input |
| `ForwardIn`, `ReturnIn` | Forward, Return | Power inputs, the commands |
| `NearDockOut`, `FarDockOut` | Power when back, Power when out | Supply outputs, on while the deck stands at that dock |

- **Presentation.** Deck and gate follow their bodies. Rails and far dock grow and move with the distance setting, drawing and collider alike. The lamp is slate while the deck stands, cyan while it is sent, ochre when something that presses on the deck itself stops it. It does not see a load that holds only the lowered gate ([deferred work](../../../_bmad-output/implementation-artifacts/deferred-work.md#drive-blocked-through-a-joined-body)).
- **Palette.** Power, order 313. **Icon:** a deck with a ball on two rails between a high and a low dock.

### Behaviour and numbers

- Power at Forward sends the deck out, power at Return brings it back; with both, neither, or no power it stays where it is and keeps its load behind the gate.
- The deck gathers speed and brakes at 1.2 m/s². That is less than the floor's slope can hold a ball against (1.35 m/s²), so a ball does not roll about on the way. A deck that is turned back therefore first glides on while it brakes: 0.8 m from 1.4 m/s, 3.8 m from 3 m/s. Turned back from about half its way at the default settings, it reaches the far dock, delivers its ball there and returns empty. The part's text tells it.
- A ball that cannot leave the far dock, because a Wall or another ball stands behind it, does not hold the deck. The rising gate lifts it: it rolls back onto the deck and comes home with it, or it stays behind on the dock. It may also fall between the rails.
- One ball up to 70 cm across, or two small balls, fit the deck. A ball between the rails can stop the deck on its way back. The part's text tells both.
- Nothing holds a ball to the deck; it is carried by contact.

**Decisions.** Acceleration and push are no settings: with a brisker start a ball rolls about on the deck, and a player could not see why. The gate is passive: the track itself opens and shuts it, so no command, power cut or stop on the way can let the load go.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A supplied slider on its side that locks without a command | present | `DockingFerryTests.StoppedOnTheWayItKeepsItsBallAndDeliversItLater` |
| A moving floor that carries a rolling ball by contact | present | `ItCarriesABallAcrossAndLetsItRollOut` |
| A free hinge that stands on a slider's body and is turned by contact alone | present | `ItCarriesABallAcrossAndLetsItRollOut`, `ResetAndASaveKeepTheMachine` |
| Endpoint contacts that feed outputs | present | `ItsOutputsOpenGatesOnlyAtTheirOwnDock` |
| Collider sizes and places bound to a parameter | present | `ItCarriesABallAcrossAndLetsItRollOut` at 1.5, 1.6 and 6 m |

Nothing is missing. **Conformance:** declaration data only. No element code, callback or engine branch. Three bodies (two moving), one slider with one drive, one free hinge, two threshold nodes; no sensor or store.

## 4. Sources

[element-062](../requirements.md#element-062): "A constrained carrier physically transfers cargo between declared docks"; "Undocked loading interlock does not bypass actual support". Campaign: chapter 5 (levels 41–50), reuse 61–100, 111–120 and 136–150.

## 5. Acceptance

Stall guards are 30 s or less.

| Row | Given / Then | Control and boundary | Test in `DockingFerryTests` |
| --- | --- | --- | --- |
| F1 | With power at Forward the deck carries a ball to the far dock and the ball rolls out | Without power both stay; both ends of the settings; four kinds of ball | `ItCarriesABallAcrossAndLetsItRollOut` |
| F2 | A ball over the near dock's edge rolls onto a waiting deck and stays aboard | While the deck is away it falls between the rails | `ABallFromTheDockNeedsTheDeck` |
| F3, F5 | Stopped on the way by a power cut, without Forward or with both commands, the deck stays and keeps its ball; when that is undone it delivers the ball. Turned back at a third of its way it brings the ball home and delivers it the next time. Turned back at 70 % of the default way it delivers first and comes home empty | The shortest usual way and the longest at the greatest speed; small and large, light and heavy balls | `StoppedOnTheWayItKeepsItsBallAndDeliversItLater`, `TurnedBackLateItUnloadsFirstAndComesHomeEmpty` |
| F4 | A Wall across the rails stops the deck, and the lamp turns ochre | A Wall beside them does not. Unhindered the lamp is slate, cyan on the way, slate at the dock | `AWallAcrossTheRailsStopsTheDeck`, `ItsLampTellsWaitingFromMoving` |
| F6 | A gate at each output is open only while the deck stands at that dock | Shut on the way and without power | `ItsOutputsOpenGatesOnlyAtTheirOwnDock` |
| F7 | A ball between the rails stops the deck on its way back | — | `ABallBetweenTheRailsStopsTheDeckOnItsWayBack` |
| F8 | Turned to another side of the bench it carries that way | — | `ATurnedFerryCarriesItsOwnWay` |
| F9 | A Docking lift whose top edge is 1 or 7 cm above the near dock loads it with two balls; both go across, and the ferry goes home and out again in a Run of thirty seconds | — | `ALiftLoadsItWithTwoBallsAndItTakesBothAcross` |
| F10 | Reset takes deck and ball home; a saved ferry keeps settings and cords and carries again | — | `ResetAndASaveKeepTheMachine` |
| F11 | Settings outside their range and wrong cords are refused | The ends of the ranges are accepted | `ValuesAndCordsItCannotTakeAreRefused` |
| F12 | A ball that a Wall keeps on the lowered gate does not hold the deck: told to return, it comes home and its gate stands up | Bowling ball, Cannonball and Basketball. Two balls with the Wall 0.7, 0.9 and 1.1 m behind the ferry's far end of travel, at 0.5, 1.5 and 3 m/s; one ball with the Wall 0.1 to 0.6 m behind the dock | `ABallThatWaitsOnTheFarDockDoesNotHoldTheDeck` |

## 6. Open questions

None.

## Package source binding

**Package:** docking_ferry.
**Named identity:** [EL-062](../invest/named-elements.md#element-062).
**Acceptance:** [element-062](../requirements.md#element-062), [sequence-task-615](../requirements.md#sequence-task-615).
**Decision:** [S372](../invest/scope-corrections.md#s372).
**Mode records:** Configuration=Adjustable.

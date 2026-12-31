# EL-054 · Linear-to-rotary converter — named-identity spec

**Current delivery (31 December 2026):** built in element batch 4, contract `_bmad-output/implementation-artifacts/spec-element-batch-4.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-054). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-054 · Linear-to-rotary converter, shown to the player as "Rack drive" · Mechanical |
| Requirement anchor | [element-054](../requirements.md#element-054) (`sequence-task-607`); scope index [todo-211](../requirements.md#todo-211) |
| Owner | [S340](../invest/scope-corrections.md#s340); slice `named-el-054` |
| Disposition | Its own part: a weight turns a shaft. [EL-053](EL-053-rotary-to-linear-converter.md) and [EL-219](EL-219-rack-and-pinion-slide.md) go the other way |
| Package | id `rack_pinion`, directory `elements/RackPinion/`, for the mechanism that it is |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `IHingeElement`, `IMechanicalTransmissionElement`, `ISceneGeometryElement`.
- **Stand (body 0, static).** A base of 0.9 × 0.12 × 0.7 m, a post and an arm behind the gear, and a cheek beside the bar.
- **Bar (body 1, slider).** 0.3 kg. A toothed bar that slides 0.6 m straight down, with a rimmed pad of 0.6 × 0.6 m on top. No drive and no spring.
- **Gear (body 2, hinge).** 0.3 kg with its belt wheel and axle. Twelve teeth, pitch radius 0.2 m. Its friction of 1.8 N·m holds the bar and a load of up to about 0.6 kg.
- **Transmission.** Bar to gear, two-way, 5 radians for each metre. A bar that sinks turns the gear forwards, the way a Motor turns.
- **Port.** `Drive` "Turning out", mechanical, with the belt wheel's rim for the belt.
- **Parameters.** None.
- **Presentation.** Bar and gear follow their bodies.
- **Palette.** Motion, order 123. **Icon:** a toothed bar with a pad beside a gear.
- **Art.** The teeth of bar and gear are solid like the rest; the gold spoke that shows the turn is printed.

### Behaviour and numbers

- A Basketball (1 kg) or anything heavier takes the bar down its whole stroke; that turns the gear by 3 radians, about half a turn.
- A Tennis ball and a Pool ball are too light. The pad holds balls up to 1 m across. The part's text names the Basketball as the lightest load, the greatest size and the turn.
- The bar stays down until Reset. What holds the gear holds the bar.

**Decisions.** The gear's size is no setting: one size fits the drawn teeth, and a gear with other teeth is another part.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A two-way transmission from a sliding to a turning coordinate, declared by a package | present | `RackPinionTests.ABallOnThePadTurnsTheGearAndWhatItsBeltDrives` |
| The same transmission in series with a belt, loaded from both ends | present | `WhatHoldsTheGearHoldsTheBar` |

Nothing is missing. **Conformance:** declaration data only. No element code, callback or engine branch. Three bodies (two moving), one slider, one hinge, one transmission; no drive, sensor or store.

## 4. Sources

[element-054](../requirements.md#element-054): "Converts actual translation and force into shaft work"; "An unmoving input supplies no rotation energy". Campaign: chapter 4 (levels 31–40), reuse 41–50, 61–90 and 136–150.

## 5. Acceptance

Stall guards are 30 s or less.

| Row | Given / Then | Control and boundary | Test in `RackPinionTests` |
| --- | --- | --- | --- |
| R1 | A ball on the pad drives the bar down; gear and belted Conveyor turn forwards by the bar's way over the gear's radius | Without its belt the Conveyor stands still | `ABallOnThePadTurnsTheGearAndWhatItsBeltDrives` |
| R2 | Without a load nothing moves and nothing turns, however the part is turned | — | `WithoutALoadNothingTurns` |
| R3 | A Basketball, a Bowling ball and a ball 1 m across take the bar to its stop | A Tennis ball and a Pool ball do not move it | `OnlyAHeavyEnoughBallMovesIt` |
| R4 | A Basketball cannot sink against a cam that carries a Bowling ball | Without the belt it sinks; a Bowling ball on the pad lifts the other one | `WhatHoldsTheGearHoldsTheBar` |
| R5 | The bar sinks its whole stroke, and the ball on it is slower than in free fall by the work of the gear's friction | — | `TheLoadPaysForTheTurning` |
| R6 | A Conveyor on its belt carries a Weight to its right, and the drive then stays down for a Run of thirty seconds | — | `ItsConveyorCarriesAWeightAndTheDriveStaysDown` |
| R7 | Reset takes bar, gear and ball home; a saved drive keeps its belt and works again | — | `ResetAndASaveKeepTheMachine` |
| R8 | A belt from a Motor and a cord are refused | — | `CordsAndBeltsItCannotTakeAreRefused` |

## 6. Open questions

None.

## Package source binding

**Package:** rack_pinion.
**Named identity:** [EL-054](../invest/named-elements.md#element-054).
**Acceptance:** [element-054](../requirements.md#element-054), [sequence-task-607](../requirements.md#sequence-task-607).
**Decision:** [S340](../invest/scope-corrections.md#s340).
**Mode records:** Configuration=Fixed.

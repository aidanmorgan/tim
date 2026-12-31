# EL-220 · Docking lift — named-identity spec

**Current delivery (31 December 2026):** built in element batch 4, contract `_bmad-output/implementation-artifacts/spec-element-batch-4.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-220). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-220 · Docking lift · Mechanical |
| Requirement anchor | [todo-429](../requirements.md#todo-429) (`sequence-task-372`) |
| Owner | Slice `named-el-220`, no earlier S owner |
| Disposition | Its own part. The [Linear pusher](CAT-039-linear_pusher.md) pushes with a head; the lift carries on a tray and lets go at the top. [EL-062 Docking ferry](EL-062-docking-ferry.md) is planned as the level sibling |
| Package | id `docking_lift`, directory `elements/DockingLift/` |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `ISupplyElement`, `ISignalElement`, `ISceneGeometryElement`, `IParameterizedGeometryElement`.
- **Frame (body 0, static).** A base of 1.4 × 0.2 × 1.3 m, which ends with the tray on the open side: a second lift whose tray rests just below the first one's plate can stand right against it, and small balls do not fall between them. At the right a plate that ends just below the raised tray's floor, two posts and a crossbar 0.83 m above the plate.
- **Tray (body 1, slider).** 1 kg. A floor of 1.2 × 0.08 × 0.9 m that slopes to the plate, two sides 0.2 m high, and a sleeve round each post. The left end is open. On the way the plate closes the right end; at the top the floor stands just above the plate and a ball rolls out over it.
- **Drive.** `Directional`, `SelfLock`, 4 m/s², power bound force × speed. The self-lock is the holding brake that the requirement names.

| Parameter | Shown as | Range | Default |
| --- | --- | --- | --- |
| `travel` | Height | 0.5–6 m | 2 m |
| `speed` | Speed | 0.25–1.2 m/s | 1 m/s |
| `force` | Force | 20–200 N | 120 N |

| Port | Shown as | Kind |
| --- | --- | --- |
| `PowerIn` | Power in | Power input |
| `UpIn`, `DownIn` | Up, Down | Power inputs, the commands |
| `LowerDockOut`, `UpperDockOut` | Power when down, Power when up | Supply outputs, on while the tray stands at that end |

- **Presentation.** The tray follows its body. Plate, posts and crossbar grow with the height setting, drawing and collider alike. The lamp is slate while the tray stands, cyan while it moves, ochre when something stops it.
- **Palette.** Motion, order 138. **Icon:** a tray with a ball between two posts.

### Behaviour and numbers

- Power at Up raises the tray, power at Down lowers it; with both, neither, or no power it stays where it is with its load.
- One Basketball, Bowling ball, Cannonball or Soccer ball, or two small balls, fit the tray. The part's text tells this.
- Nothing holds a ball to the tray; it is carried by contact. A ball on the open edge falls.
- A ball under the raised tray stops it on its way down. The part's text tells this.
- A default Battery gives 120 W. At 1.2 m/s, the greatest speed, that pushes with 100 N: enough for the tray with a Cannonball (69 N) and with two Bowling balls (88 N), the heaviest loads that the text allows. A greater speed would leave them below, whatever the Force.
- Parts on one Battery share its power, also while they stand, so heavy loads want a Battery of their own. The part's text tells this.

**Decisions.** The acceleration is fixed at 4 m/s², below gravity, so that a ball never leaves a tray that starts down; it is no setting, because a player could not see its effect. The interlock of the requirement is wiring: the two outputs feed gates at the two ends.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A supplied slider that lifts within its force and locks without a command | present | `DockingLiftTests.ItLiftsOnlyWhatItsForceCanCarry`, `WithoutPowerTheLoadedTrayStaysWhereItIs` |
| Endpoint contacts that feed outputs | present | `ItsOutputsOpenGatesOnlyAtTheirOwnDock` |
| Collider sizes and places bound to a parameter | present | `ItCarriesABallUpAndLetsItRollOutAtTheTop` at 0.5, 2 and 6 m |

Nothing is missing. **Conformance:** declaration data only. No element code, callback or engine branch. Two bodies (one moving), one slider with one drive, two threshold nodes; no sensor or store.

## 4. Sources

[todo-429](../requirements.md#todo-429): "Guided supplied tray, upper/lower dock outputs and loading/unloading interlocks; explicit holding brake. Cargo stays physically supported through travel." Campaign: chapter 5 (levels 41–50), reuse 61–100, 111–120 and 136–150.

## 5. Acceptance

Stall guards are 30 s or less.

| Row | Given / Then | Control and boundary | Test in `DockingLiftTests` |
| --- | --- | --- | --- |
| L1 | With power at Up a ball rides to the top and rolls out over the plate | Without power it stays below; the lowest, the usual and the greatest height; four kinds of ball, and one of 70 cm, the largest that the text promises | `ItCarriesABallUpAndLetsItRollOutAtTheTop` |
| L1 | At the greatest speed, with the usual Force and one Battery, a Cannonball rises and rolls out, and so do two Bowling balls | — | `AtTheGreatestSpeedItStillLiftsTheHeaviestLoads` |
| L2 | Power cut on the way: tray and ball stay, and go on when it returns | — | `WithoutPowerTheLoadedTrayStaysWhereItIs` |
| L2 | A ball that is pushed off on the way falls to the bench, and the tray goes on to the top | — | `ABallPushedOffOnTheWayFallsAndTheTrayGoesOn` |
| L3 | A Wall across the way stops the tray, and the lamp turns ochre | A Wall beside the way does not; then the lamp is slate, cyan on the way, slate at the top | `AWallInTheWayStopsTheTray` |
| L3 | A ball under the raised tray stops it on its way down, and the lamp turns ochre | — | `ABallUnderTheRaisedTrayStopsItOnItsWayDown` |
| L4 | The ball stays on a tray that goes down at the fastest setting | — | `TheBallStaysOnATrayThatGoesDown` |
| L5 | A tray that is set too weak does not lift a Bowling ball | With a greater force it does; empty, both rise | `ItLiftsOnlyWhatItsForceCanCarry` |
| L6 | A ball on the open edge falls to the bench | One in the middle stays | `ABallOverTheOpenEdgeFalls` |
| L7 | A gate at each output is open only while the tray stands at that end | Shut on the way and without power | `ItsOutputsOpenGatesOnlyAtTheirOwnDock` |
| L7 | A ball waits at a gate that the lower dock's output opens, comes aboard when the tray is down, and leaves through a gate that the upper dock's output opens | While the tray is at the other end each gate keeps it back | `ABallPassesAGateAtEachDockOnlyWhenTheTrayIsThere` |
| L7 | With both commands or neither the tray stays | — | `BothCommandsOrNeitherHoldTheTray` |
| L8 | Two lifts in a row take two balls up, and both go down and up again in a Run of thirty seconds | — | `TwoLiftsInARowTakeTwoBallsUpForAWholeRun` |
| L9 | Reset takes tray and ball home; a saved lift keeps settings and cords and carries again | — | `ResetAndASaveKeepTheMachine` |
| L10 | Settings outside their range and wrong cords are refused | The ends of the ranges are accepted | `ValuesAndCordsItCannotTakeAreRefused` |

## 6. Open questions

None.

## Package source binding

**Package:** docking_lift.
**Named identity:** [EL-220](../invest/named-elements.md#element-220).
**Acceptance:** [todo-429](../requirements.md#todo-429), [sequence-task-372](../requirements.md#sequence-task-372).
**Mode records:** Configuration=Adjustable.

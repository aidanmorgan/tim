# EL-116 · Passive wheel — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-116). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-116 · Passive wheel · Construction. The player sees "Wheel" |
| Requirement anchor | [element-116](../requirements.md#element-116) (`sequence-task-669`); scope index [gap-03](../requirements.md#gap-03) |
| Owner | [S330](../invest/scope-corrections.md#s330); slice `named-el-116` |
| Disposition | Single element: the loose wheel. [EL-117 Axle](EL-117-axle.md) and [GAP-04 Driven wheel](GAP-04-driven-wheel.md) are later parts and need engine work |
| Package | id `passive_wheel`, directory `elements/PassiveWheel/` |

## 2. Declaration

- **Interfaces.** `IMechanicalElement`, `ISceneGeometryElement`. One dynamic body; no joint, port, parameter or store.
- **Body.** A solid cylinder of radius 0.3 m and width 0.2 m that stands on its tread, axle along Z, 0.5 kg, with that cylinder's inertia.
- **Material.** Restitution 0.1, friction 0.8, rolling resistance 0.03: a rubber tyre.
- **Palette.** Motion, order 111. **Icon:** the wheel seen from its side.
- **Art.** Navy tyre, ochre rim, cream disc, navy spokes with one ochre spoke, and a brass hub, so that a player sees it turn. All of it lies within half a millimetre of the solid cylinder.

### Behaviour and numbers

- It stands still on the level, and leaned 10° over it rights itself.
- On a 10° slope it rolls without slipping. On 60° it slides as it turns, at about three quarters of the speed over the ground.
- Off a slope at 1.64 m/s it rolls 7.1 m on and stops, still standing.
- A Basketball that rolls into it sets it going at 1.4 m/s. A Wall stops it.

**Decision.** No hub socket: nothing could join it yet. It comes with the Axle.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A rolling cylinder with grip and rolling resistance | present | `WheelTests.ItRollsDownASlope` |

Nothing is missing. **Conformance:** declaration data only; contact, friction, rolling resistance and gravity on one body with one collider. No element code, callback or engine branch.

## 4. Sources

[element-116](../requirements.md#element-116): "Round body rolls according to friction and applied load"; "No hidden drive on level ground". Campaign: level 18 with the Axle, practice 19, reuse 37, 68 and 138. The chassis lessons wait for the Axle. No legacy wheel exists.

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| W1 | On the level a wheel stays where it is put | One that leans 10° rights itself and comes to rest | `WheelTests.ItStandsStillOnTheLevel` |
| W2, W4 | Down 10° its spin is within 5 % of its speed over its radius | On 60° it slips: below 90 % | `ItRollsDownASlope` |
| W3 | Past the slope's foot it never gets faster, rolls on at least a metre and stops standing | — | `ItCoastsToAStopOnTheBench` |
| W5 | A Basketball sets it rolling, and a Wall stops it without letting it in | — | `ABallSetsItRollingAndAWallStopsIt` |
| W6 | Reset while it rolls puts it back at rest; the saved machine rolls again | — | `ResetAndASaveRepeatTheRoll` |
| W7 | Every drawn solid is solid | — | `VisibleSolidColliderTests` row |

## 6. Open questions

None.

## Package source binding

**Package:** passive_wheel.
**Named identity:** [EL-116](../invest/named-elements.md#element-116).
**Acceptance:** [element-116](../requirements.md#element-116), [sequence-task-669](../requirements.md#sequence-task-669).
**Decision:** [S330](../invest/scope-corrections.md#s330).
**Mode records:** Configuration=Fixed.

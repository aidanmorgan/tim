# EL-156 · Single-lobe cam — named-identity spec

**Current delivery (31 December 2026):** built in element batch 4, contract `_bmad-output/implementation-artifacts/spec-element-batch-4.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-156). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-156 · Single-lobe cam · Mechanical |
| Requirement anchor | [element-156](../requirements.md#element-156) (`sequence-task-709`); scope indexes [todo-424](../requirements.md#todo-424) and [todo-375](../requirements.md#todo-375) |
| Owner | [S344](../invest/scope-corrections.md#s344); slice `named-el-156` |
| Disposition | One of three cams with [EL-157](EL-157-double-lobe-cam.md) and [EL-158](EL-158-rise-hold-fall-cam.md). They share the stand, the table, the port and the materials below, and differ in the lobe, which decides the motion, and in the gold marks on the base |
| Package | id `eccentric_cam`, directory `elements/EccentricCam/` (the planned `cam_single` would put the solver's word "single" into the list of element names that it must not hold) |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `IHingeElement`, `ISceneGeometryElement`.
- **Stand (body 0, static).** A base of 1.1 × 0.16 × 0.8 m, two posts and a crossbar behind the lobe, a bearing block for the axle, and a guide on each side of the table's stem. One gold knob stands at each end of the base.
- **Table (body 1, slider).** 0.4 kg. A foot 0.5 m wide stands on the lobe; its stem carries a table of 0.6 × 0.5 m with a rim. It slides straight up, from 5 mm below its rest to 0.2 m above it. No drive; a weak spring (20 N/m) keeps it on the lobe when the part lies on its side.
- **Lobe (body 2, hinge).** A round disc, radius 0.3 m, whose axle is 0.075 m off its middle. With its belt wheel (radius 0.13 m) and axle it weighs 0.6 kg and turns freely, with 0.02 N·m of friction. It hangs straight down at the start.
- **Port.** `DriveIn` "Turning in", mechanical, with the belt wheel's rim for the belt.
- **Material.** Lobe and table have friction 0.1 and do not bounce.
- **Parameters.** None.
- **Presentation.** Lobe and table follow their bodies.
- **Palette.** Motion, order 126. **Icon:** a table on a disc with its axle above the middle.
- **Art.** Navy base, belt wheel and axle, slate stand, ochre disc, green table. A gold mark at the tip of the disc goes through to both faces, and a gold spoke on the belt wheel points the same way, so the turn is seen from the front and from behind. Every drawn solid has its collider; mark and spoke are printed.

### Behaviour and numbers

- Turned by the angle θ, the table stands 0.075 × (1 − cos θ) m above its rest: 0.15 m at the top, once a turn, in both directions.
- A ball on the table begins to hop at about 12 rad/s, two turns a second; the text tells this figure. The table itself keeps to the disc up to about 15 rad/s. Above that it jumps; it stays between its guides at the Motor's fastest.
- It carries a Tennis ball and a Cannonball, the heaviest one, at the Motor's own setting.
- A Motor of 0.45 N·m turns it about 0.9 rad, raises the table 3 cm and stops there. With 0.1 N·m it does not turn at all.
- It works upright and on every side. Upside down the table falls to the far end of its guides, 0.2 m from its rest, where the lobe does not reach it: only the weak spring pulls it back. The parts' texts tell this.

**Decisions.** The lift is fixed at 0.15 m: no requirement asks for a size setting. The table has no socket: it acts on other parts by contact.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Contact between a turning lobe and a guided slider of the same part | present | `CamTests.TheTableStandsAsHighAsTheOutlineUnderIt` |
| A free hinge turned by a belt, loaded by that contact | present | `AMotorTooWeakToLiftStopsOnTheRise` |

Nothing is missing. **Conformance:** declaration data only; hinge, slider and contact laws. No element code, callback or engine branch. Three bodies (two moving), one slider, one hinge; no drive, sensor or store.

## 4. Sources

[element-156](../requirements.md#element-156): "One geometric lobe drives one follower lift per revolution"; "Partial rotation yields only its actual profile displacement". Campaign: "each cam profile", first use levels 31–40, reuse 41–50, 61–90 and 136–150.

## 5. Acceptance

The same rows hold for the three cams; each test has a case for each. Stall guards are 30 s or less.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| C1, C5 | In three turns the table goes up as often as the cam has lobes, each time by the lobe's height | A Reverse gear turns it the other way | `CamTests.ItLiftsAsOftenAsItHasLobes` |
| C2 | At every angle the table stands on the drawn outline; a shaft stopped on the rise keeps it at that height for five seconds | — | `TheTableStandsAsHighAsTheOutlineUnderIt` |
| C2h | The hold cam is at the top for over a quarter of each turn | Twice the speed keeps the share; the single cam is there for a tenth | `TheHoldCamKeepsItsTableUpForAQuarterTurn` |
| C3 | Without a belt nothing rises | — | `WithoutABeltItNeverLifts` |
| C4 | A ball on the table hops from about the speed that the text names | At nine tenths of that speed it stays on the table. At the Motor's fastest the table jumps, between its guides | `ABallHopsFromTheSpeedThatTheTextTells`, `AtTheFastestTheTableStaysBetweenItsGuides` |
| C6 | A Motor of 0.45 N·m is too weak. The single cam turns, raises its table and stops on the rise; the hold cam turns until its lobe meets the table and stops there; the double cam does not start, because its table lies on both lobes from the first | With 1.8 N·m each raises its table | `AMotorTooWeakToLiftStopsOnTheRise` |
| C7 | A Tennis ball and a Cannonball go up and down with the table and stay aboard for ten seconds | — | `ItCarriesABallAtOneTurnASecond` |
| C8 | Reset takes lobe and table home, and a saved cam keeps its belt and lifts again | — | `ResetAndASaveKeepTheMachine` |
| C9 | A cord into the shaft is refused | — | `ACordIntoTheShaftIsRefused` |
| C10 | The marked tip is up when the table is highest; lobe and table are drawn on their bodies; every drawn solid is solid | — | `TheMarkedTipIsUnderTheTableWhenItIsHighest`; `VisibleSolidColliderTests` rows |
| C11 | On its side the table follows its lobe | Upside down it hangs clear of the lobe | `ItWorksOnItsSideButNotUpsideDown` |

## 6. Open questions

None.

## Package source binding

**Package:** eccentric_cam.
**Named identity:** [EL-156](../invest/named-elements.md#element-156).
**Acceptance:** [element-156](../requirements.md#element-156), [sequence-task-709](../requirements.md#sequence-task-709).
**Decision:** [S344](../invest/scope-corrections.md#s344).
**Mode records:** Configuration=Fixed.

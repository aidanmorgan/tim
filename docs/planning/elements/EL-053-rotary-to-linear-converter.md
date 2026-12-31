# EL-053 · Rotary-to-linear converter — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-053). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-053 · Rotary-to-linear converter · Mechanical. The player sees "Screw slide" |
| Requirement anchor | [element-053](../requirements.md#element-053) (`sequence-task-606`); scope index [todo-211](../requirements.md#todo-211) |
| Owner | [S339](../invest/scope-corrections.md#s339); slice `named-el-053` |
| Disposition | Single element. [EL-054](EL-054-linear-to-rotary-converter.md) is the opposite conversion. [EL-219 Rack-and-pinion slide](EL-219-rack-and-pinion-slide.md) adds a part fixed to its carriage; this one pushes by contact only |
| Package | id `screw_slide`, directory `elements/ScrewSlide/` (solver code already uses the word "rotary", which the package isolation guard refuses in an id) |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `IHingeElement`, `IMechanicalTransmissionElement`, `ISceneGeometryElement`.
- **Bed (body 0, static).** 1.6 m long and 0.5 m wide with two rails and a round rod between them.
- **Block (body 1, slider).** 0.5 × 0.3 × 0.5 m, 1 kg, sliding 1 m along +X from the wheel's end. No drive and no spring.
- **Wheel (body 2, hinge).** The Clutch's input wheel: radius 0.28 m, width 0.13 m, 0.25 kg, on a free axle with 0.02 N·m of friction.
- **Screw.** One two-way transmission: the block goes `lead` metres for each radian of the wheel, and a load on the block pushes back on the wheel.
- **Port.** `DriveIn` "Turning in", mechanical, with the wheel's rim for the belt.
- **Material.** Block and rails have friction 0.3.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `lead`, "Slide rate" | Real, m per radian | 0.025 to 0.2 | 0.05 | With a default Motor the block crosses in about 3.3 s |

- **Presentation.** Block and wheel follow their bodies; the thread on the rod turns with the wheel.
- **Palette.** Motion, order 122. **Icon:** a block on a screw with a wheel at one end.
- **Art.** Slate bed and rails on navy feet, a steel rod with a navy thread, an ochre block with a printed arrow, an ochre wheel with navy spokes. A navy gear housing, 0.22 × 0.30 × 0.40 m, stands where the wheel's axle meets the end of the screw; it is solid and part of the static bed. The thread is wound so that its crests travel with the block, with the wheel and the thread turning by the same angle. Its pitch is drawn once and does not follow the slide rate. The rod is a true cylinder; its thread stands half a millimetre proud of it. Every other drawn solid has its collider.

### Behaviour and numbers

- In 2 s a default Motor (6 rad/s) moves the block 0.30 m at 0.025 m per radian and 0.60 m at 0.05.
- It pushes a Basketball or a Bowling ball half a metre and more.
- A Wall stops the block, the wheel and the Motor, and no energy is lost while they stand.
- Stood on end it lifts its block 0.96 m. When the power goes the block sinks and turns the wheel back. Hung over with no belt it falls at about a fifth of free fall. The description says that nothing locks it.

**Decisions.** It does not lock: a one-way screw would be a second law, and "blocked output loads the input" needs both ways. The stroke is fixed. The block starts at the wheel's end. It has no pass-through output.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Transmission between a hinge and a slider, with its ratio bound to a parameter | present | `ScrewSlideTests.TheBlockFollowsTheWheel` |
| A load on the block that stalls its Motor | present | `ABlockedSlideStallsItsMotor` |
| A turning collar of art from a committed angle | present | `TheThreadTravelsWithTheBlock`; page check in the batch run log |

Nothing is missing. **Conformance:** declaration data only; hinge, slider, transmission and contact laws. No element code, callback or engine branch. Three bodies (two moving), one slider, one hinge, one transmission; no drive, sensor or store.

## 4. Sources

[element-053](../requirements.md#element-053): "Converts shaft work into bounded translation through a declared linkage"; "Blocked output loads the input; no command-only displacement". Campaign: level 35, reuse in chapters 5, 7 to 9 and 14 to 15.

## 5. Acceptance

Stall guards are 5 s or less.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1 | Under way the block goes the set slide for each radian of the wheel | The same slide without a belt stays; shortest, default and longest setting | `ScrewSlideTests.TheBlockFollowsTheWheel` |
| A2, A6 | Stood on end it lifts its block while the Motor runs; without power the block sinks and turns the wheel back, the set slide for each radian | — | `StoodOnEndItLiftsAndSinksAgain` |
| A3 | A Wall stops the block, the wheel and the Motor, without loss while they stand | — | `ABlockedSlideStallsItsMotor` |
| A4 | A Basketball and a Bowling ball before the block are taken at least half a metre | — | `ItPushesALoadAlong` |
| A5 | It stops at both ends of the bed, the wheel with it | The strongest Motor at the slowest screw; a Reverse gear | `ItStopsAtTheEndsOfTheBed` |
| A6b | Hung over with no belt it sinks at a fifth of free fall | A level one stays | `ItsOwnWeightTurnsTheWheel` |
| A7, A8 | Reset takes the block home; a save keeps the setting and the belt | — | `ResetAndASaveKeepTheMachine` |
| A9, A10 | A slide outside its range, an electrical wire and a second belt are refused | — | `WrongConnectionsAndSettingsAreRefused` |
| A11 | The block's joint is the authored one | — | `ItsSliderIsTheAuthoredOne` |
| A12 | The arrow is printed flat, and every drawn solid is solid | — | `TheMarkingsArePrinted`; `VisibleSolidColliderTests` row |
| A13 | After a small turn the thread's crests have moved to the side the block has moved to | The Motor lifts the block; the block sinks | `TheThreadTravelsWithTheBlock` |

## 6. Open questions

None.

## Package source binding

**Package:** screw_slide.
**Named identity:** [EL-053](../invest/named-elements.md#element-053).
**Acceptance:** [element-053](../requirements.md#element-053), [sequence-task-606](../requirements.md#sequence-task-606).
**Decision:** [S339](../invest/scope-corrections.md#s339).
**Mode records:** Configuration=Adjustable.

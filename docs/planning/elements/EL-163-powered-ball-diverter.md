# EL-163 · Powered ball diverter — named-identity spec

**Current delivery (31 December 2026):** built in element batch 3, contract `_bmad-output/implementation-artifacts/spec-element-batch-3.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-163). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-163 · Powered ball diverter · Mechanical. The player sees "Powered diverter" |
| Requirement anchor | [element-163](../requirements.md#element-163) (`sequence-task-716`); scope index [todo-246](../requirements.md#todo-246) |
| Owner | [S374](../invest/scope-corrections.md#s374); slice `named-el-163` |
| Disposition | Single element. [EL-162](EL-162-fixed-ball-diverter.md) is set before Run, and [EL-164](EL-164-alternating-ball-diverter.md) is changed by the balls |
| Package | id `diverter_powered`, directory `elements/DiverterPowered/` |

## 2. Declaration

- **Interfaces.** `ISliderElement`, `IHingeElement`, `IMechanicalTransmissionElement`, `ISupplyElement`, `ISceneGeometryElement`.
- **Tray (body 0, static).** An inlet lane that flares into two parallel lanes with a divider, walls 0.45 to 0.53 m high, falling 8° along +X. The gold lane is in front (+Z), the blue lane behind. A column at the fork carries a gearbox above the balls.
- **Bar (body 1, slider).** 0.5 × 0.06 × 0.06 m, 0.3 kg, sliding 0.0796 m down the tray in the gearbox. Drive: 750 N at 0.06 m/s, stopping acceleration 1 m/s², `Directional`, `SelfLock`.
- **Blade (body 2, hinge).** A panel 1.04 × 0.4 × 0.06 m on an upright post at the divider's nose, 1 kg, with the centre of mass and inertia of that compound. It swings 57°, from 28.5° one way to 28.5° the other. Parked, its end stands behind the line of the inlet's walls, so no ball can rest against it. Its stops stand a third of a degree outside the bar's.
- **Gear.** One two-way transmission between bar and blade, radius 0.08 m. So the bar gives the blade 60 N·m.
- **Material.** Tray and blade have friction 0: a ball that the blade presses against a wall slides out past it.
- **Ports.** Three electrical inputs about 1 m or more apart: `PowerIn` "Power in" on the inlet's side, `SelectBlueIn` "Blue lane" and `SelectGoldIn` "Gold lane" along the front wall, each beside a printed label in its lane's colour.
- **Parameters.** None.
- **Presentation.** Bar and blade follow their bodies. The lamp on the gearbox is slate at rest, blue while the motor drives the blade, also when a ball holds it, and gold while both lanes are asked for.
- **Palette.** Motion, order 115.
- **Art.** Slate tray and walls, so that they stand out from the pale bench, navy column, gearbox and legs, ochre blade and bar; stripes, labels and lamp printed flat. Every other drawn solid has its own collider.

### Behaviour and numbers

- **Supply.** The drive takes 45 W at full speed, so one ordinary 120 W Battery gives the whole push, also against a held load.
- **Time.** A swing takes 1.35 s. A ball already past the blade keeps its lane.
- **A ball in the way.** The blade never goes through a ball; its middle never came nearer to a ball's centre than the radius plus 0.03 m. A ball that arrives while it swings can be knocked back up the tray. A Basketball met a quarter of a second after the command rolled back out of the inlet, where nothing stood behind it; other balls came down again within 3.5 s. The description says that a ball can be knocked back.
- **Queues.** Queues of three and four balls of mixed sizes, settled against a blade that was cut anywhere in its swing, all run out when the power is back.
- **Two abreast.** Two Cannonballs that arrive side by side from a wider Ramp can wedge at the inlet's mouth, 0.96 m wide, as at any narrow entrance. Balls that come one behind another do not, and the description asks for that.
- **Size.** A ball 0.82 m across takes either lane and one of 0.86 m stops between blade and wall. The description promises 0.80 m.
- **Lamp.** It stays blue while the motor pushes against a ball, because the ball touches the blade and not the driven bar ([deferred work](../../../_bmad-output/implementation-artifacts/deferred-work.md#drive-blocked-through-a-joined-body)). The description says so.
- **A full lane.** Three dammed Cannonballs are pushed aside; four stop the blade at 7°, and it finishes when the lane opens or goes back when told to.

**Decisions.** The drafted sliding wedge became a swinging blade: a wedge that slides across the fork can pin a ball against a wall, and a swinging blade sweeps it out. The engine has no supplied position drive for a hinge, so a supplied bar turns it through a gear; both are delivered laws. The two lane commands are electrical, as the Linear pusher's are. Without power, with no command or with both the blade stays where it is.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| Supplied slider with two commands and self-lock | present | `DiverterPoweredTests.PowerAtALaneSendsTheNextBallThere` |
| Transmission between a slider and a hinge of one part | present | `SixteenSwingsDoNotWearTheGear` |
| A hinged body that meets balls | present | `TheMovingBladeIsSolid` |

Nothing is missing. **Conformance:** declaration data only; prismatic drive, transmission, hinge and contact laws. No element code, callback or engine branch. Three bodies (two moving), one slider, one hinge, one transmission, no sensor or store.

## 4. Sources

[element-163](../requirements.md#element-163): "Finite-work actuator changes a routing blade after a command"; "Missing supply or a jam prevents instant route switching". Campaign: level 27, reuse in chapters 5, 12 and 14 to 15. No legacy diverter exists.

## 5. Acceptance

Angles are read to 1°; stall guards are 12 s or less.

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A2 | Power at Blue lane with Power in sends the next ball down the blue lane; the smallest and largest balls too | Either one missing, or both lanes asked for: the ball takes the gold lane | `DiverterPoweredTests.PowerAtALaneSendsTheNextBallThere` |
| A3 | A quarter of a second after the command the blade has not reached the middle, and a ball past it keeps its lane | A1 | `ABallPastTheBladeKeepsItsLane` |
| A4 | Four Cannonballs dammed in the gold lane stop the blade and none is passed through; opened, it finishes | Sent back instead, it returns | `AFullLaneStopsTheBladeUntilItClears` |
| A5 | Cut part way, the blade stops and holds; supplied again, it finishes | — | `ACutPartWayHoldsTheBlade` |
| A5b | After sixteen swings it still ends within 1° of its place | — | `SixteenSwingsDoNotWearTheGear` |
| A5c | Four balls of three sizes, settled against a blade cut part way, all leave by the lane when the power is back | — | `AQueueSettledOnAStoppedBladeRunsOut` |
| A6 | A ball that meets the blade at any point of its swing stays outside it and leaves by a lane or the inlet | Three balls | `TheMovingBladeIsSolid` |
| A7 | A signal is refused at a lane socket | — | `ASignalIsRefusedAtALaneSocket` |
| A8 | Reset brings the blade back; the saved machine swings it again | — | `ResetAndASaveKeepTheMachine` |
| A9 | The bar's joint is the authored one | — | `ItsSliderIsTheAuthoredOne` |
| A10 | Markings are printed flat, and every drawn solid is solid | — | `TheMarkingsArePrinted`; `VisibleSolidColliderTests` row |

## 6. Open questions

None.

## Package source binding

**Package:** diverter_powered.
**Named identity:** [EL-163](../invest/named-elements.md#element-163).
**Acceptance:** [element-163](../requirements.md#element-163), [sequence-task-716](../requirements.md#sequence-task-716).
**Decision:** [S374](../invest/scope-corrections.md#s374).
**Mode records:** Configuration=Fixed.

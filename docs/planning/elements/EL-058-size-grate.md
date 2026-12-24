# EL-058 · Size grate declaration readiness spec

**Current delivery (24 October 2026):** [EL-058 delivery slice](../invest/named-elements.md#element-058). Apply the [package/bundle architecture](../../design/architecture-and-isolation.md) and [native unit/integration acceptance](../../testing-guidance.md); browser qualification is deferred until every named element passes. Pinned legacy citations describe the harvest baseline, not current implementation instructions.

Story 7.0 named-identity spec. Baseline commit `a6c914e`. Legacy citations use `path@a6c914e:Lstart-Lend` and stay retrievable from git history after the Epic 7 purge. Values marked **proposed** are design values the owner may revise.

Deepened to build-ready detail on 21 November 2026 against checkout `8d1d68aa`; every `path:line` outside section 4 was read in that checkout. Values are starting values under [D1](../invest/delivery-batches.md#3-family-level-decisions).

## 1. Identity

| Field | Value |
| --- | --- |
| ID | EL-058 |
| Name | Size grate |
| Type | Mechanical |
| Requirement anchor | [element-058](../requirements.md#element-058) (sequence-task-611); scope index [todo-320](../requirements.md#todo-320); integration [sequence-task-371](../requirements.md#sequence-task-371) |
| Named entry | [named-elements.md#element-058](../invest/named-elements.md#element-058); proof owner S367 |
| CAT spec refined or extended | none. Related: [CAT-001 ball](CAT-001-ball.md), [CAT-014 bowling](CAT-014-bowling.md) and the Tennis ball (the sizes it separates), [CAT-004 basket](CAT-004-basket.md) (catch below), [CAT-066 wall](CAT-066-wall.md) (static panel family) |
| Related identities | [EL-059 weight tray](EL-059-weight-tray.md) (sorts by mass), [EL-060 electromagnet](EL-060-electromagnet.md) (sorts by material), [EL-071 straight metal ball pipe](EL-071-straight-metal-ball-pipe.md) (its 0.62 m gauge was withdrawn by D12; no shared value remains) |
| Roadmap story | [EL-058 delivery slice](../invest/named-elements.md#element-058); canonical proof owner and prerequisite decisions are recorded there. |
| Status | implemented 24 December 2026 in element batch 1; not published, and complete only when its live playtest passes |
| Disposition | To deliver as a single element. Not a duplicate: no delivered part has a size-selecting opening |
| Package | id `size_grate`, directory `elements/SizeGrate/`, class `SizeGrateElementDeclaration` |
| Coverage binding | The last section of this spec. No CAT number |
| delivery-batches class | 1b run "Static geometry" ("static boxes and multi-body scene geometry as in Wall, Funnel and Receiver"). **Confirmed** as declarable from data; its own tests are the first to exercise a sphere on two parallel edges |

## 2. Declaration

Shape followed: `elements/Wall/WallElementDeclaration.cs` (static box body with parameter-bound extents) with the multi-box scene body of `elements/Receiver/ReceiverElementDeclaration.cs` and the per-collider offsets of `elements/Pipe/PipeElementDeclaration.cs:53`–`:54`.

**Interfaces.** `IMechanicalElement` (`CuriousContraptions.Abstractions.Mechanical/MechanicalContracts.cs:7`), `ISceneGeometryElement` (`CuriousContraptions.Abstractions/SceneGeometry.cs:10`), `IParameterizedGeometryElement` (`SceneGeometry.cs:29`). `KinematicMode.Static`, no target class, zero mass frame, `SupportedDomains` Mechanical, footprint 1 body, 0 moving.

**Body and colliders.** One static body, five box colliders: a comb of four parallel tines joined by one head rail, giving three slots of clear width `opening`. Local frame: tines run along Z, slots are spaced along X, the top faces lie in the plane y = +0.06. With o = `opening`:

| Collider | Box half extents (m) | Centre (m) |
| --- | --- | --- |
| 0–3 tines | (0.06, 0.06, 1.20) | x = −1.5·o − 0.18, −0.5·o − 0.06, +0.5·o + 0.06, +1.5·o + 0.18; y 0; z 0 |
| 4 head rail | (1.5·o + 0.24, 0.06, 0.06) | (0, 0, −1.26) |

At the default the part is 2.34 m wide and 2.52 m long. The tips at z = +1.2 are open. Bindings are `ColliderParameterBinding` rows (`SceneGeometry.cs:27`): `OffsetX` on colliders 0–3 with (multiplier, offset) = (−1.5, −0.18), (−0.5, −0.06), (0.5, 0.06), (1.5, 0.18), and `HalfExtentX` on collider 4 with (1.5, 0.24).

**Material** (`MaterialProperties` order restitution, friction, rolling resistance, bounce threshold): (0.3, 0.3, 0, 0.1). A dull bar: an oversize ball settles on the tines instead of bouncing off the part.

**Parameters.**

| Key | Kind | Unit | Default | Min | Max | Editor policy | Run edit |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `opening` | Real | Metre | 0.62 | 0.3 | 1.2 | Reject | BuildOnly |

**Ports, stores, events.** None. Passage is geometry only.

**Presentation.** `PickRadius` 1.8, no resize axes. Parameter bindings (`PresentationParameterBinding`, `CuriousContraptions.Abstractions/ElementPresentation.cs:119`): `LocalX` on `Visual/Tine_0`…`Visual/Tine_3` with the four collider (multiplier, offset) pairs; `ScaleX` on `Visual/HeadRail` (drawn at its default length, 2.34 m) with (3, 0.48) divided by 2.34. No state bindings.

**Palette.** Category `ElementCategory.Structure`, palette order 511 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md)), display name "Size grate", colour `#c28f52` (the wall family, [visual design](../../design/visual-and-ux-design.md#colour-system)).

### Art and solidity

| Node | Mesh and dimensions (m) | Class |
| --- | --- | --- |
| `Visual/Tine_0`…`Tine_3` | box 0.12 × 0.12 × 2.4 | solid, colliders 0–3 |
| `Visual/HeadRail` | box (3·o + 0.48) × 0.12 × 0.12 | solid, collider 4 |
| `Visual/GaugeMark` | a gold ball between two bars, printed flush on the head rail top | decorative: printed flat |

Colours ([visual design](../../design/visual-and-ux-design.md#colour-system)): tines Slate `#556573`, as iron bars (owner, 24 December 2026: a part must be recognisable as the real thing; the part-body cream of owner decision 4 vanished against the cream bench), head rail Navy `#293954`, gauge mark Gold `#f7cb52`. The earlier corner studs are dropped: a proud stud needs a collider. Icon: a four-tine comb seen from above with a small ball dropping through a slot and a large ball resting across two tines. At a glance it differs from the Wall by being open bars, not a slab, and from the Ramp by having no surface.

### Behaviour and numbers

- **Law.** Rigid contact only. A sphere of diameter d passes a slot when d < o and is carried on two tines when d > o, sitting √(r² − (o/2)²) above the tine tops. Nothing reads a part id, so identity cannot select passage.
- **Why parallel slots, not the 3 × 3 square grid first proposed.** In a square cell an oversize ball seats on four edges and sags up to its own radius (0.20 m for the Basketball at 0.62 m), so the grate clogs after one ball and cannot be cleared by tilting. On parallel tines the same ball rolls along the bars and leaves over the open tips when the part is pitched, while fitting cargo drops through: the grate sorts a stream. It also needs five colliders instead of eight and binds only the X components that delivered parts already bind.
- **Bar section 0.12 m.** The Wall's minimum thickness (`elements/Wall/WallElementDeclaration.cs:30`), the thinnest static box a delivered part admits.
- **Default 0.62 m against delivered balls.** Tennis ball 0.50 m across (radius default 0.25, `elements/TennisBall/TennisBallElementDeclaration.cs:18`), Bowling ball 0.56 m (`elements/BowlingBall/bowling.tscn:13`), Basketball 0.68 m (`elements/Ball/ball.tscn:25`). Pass and carry cases are judged against a ball's widest collider: the Basketball's seam is printed (owner ruling, 16 December 2026) and so is the Tennis ball's (owner decision 24i), so each one's widest collider is its sphere. The default passes the Tennis and Bowling balls with 0.06 m and 0.03 m clearance per side and carries the Basketball with at least 0.03 m interference per side.
- **Range 0.3–1.2 m.** 0.3 m stops every delivered ball; 1.2 m passes all three and stays under the 1.3 m pipe bore (`elements/Pipe/PipeElementDeclaration.cs:9`–`:12`), so a grate never needs to out-gauge a pipe.
- **Feeding speed.** A fitting ball crossing the slots sideways faster than about 1.5 m/s can skip a slot before it has dropped; that is ordinary motion, not a defect. Lessons feed along the slots or from above.

## 3. Engine capabilities (capability probe)

| Capability | Status | Symbol | Exercising test or owner |
| --- | --- | --- | --- |
| Static multi-box body from scene geometry | *present* | `ISceneGeometryElement` `SceneGeometry.cs:10`; Receiver `elements/Receiver/ReceiverElementDeclaration.cs:66` | `CuriousContraptions.tests/CatalogueIntegrationTests.cs:200` (payloads reach or miss the five-wall Receiver) |
| Sphere against a static box, no pass-through at speed | *present* | Wall `WallElementDeclaration.cs:47` | `CuriousContraptions.tests/WorkshopWallTests.cs:88` (4 and 64 m/s) |
| Collider extent and offset bound to a real parameter | *present* | `ColliderParameterBinding` `SceneGeometry.cs:27`; Pipe `PipeElementDeclaration.cs:53` | `CuriousContraptions.tests/WorkshopPipeLengthTests.cs:54`; `CuriousContraptions.tests/WorkshopWallTests.cs:15` |
| Art position and scale bound to a parameter | *present* | `PresentationParameterBinding` `ElementPresentation.cs:119`; Pipe `PipeElementDeclaration.cs:23` | `CuriousContraptions.tests/WorkshopPipeLengthTests.cs:144` |
| Parameter admission and refusal at every seam | *present* | `ParameterDescriptor` `CuriousContraptions.Abstractions/ParameterDescriptor.cs:52` | `CuriousContraptions.tests/WorkshopWallTests.cs:55` |
| Run/Reset and save/load of any placed package | *present* | generic | `CuriousContraptions.tests/CatalogueIntegrationTests.cs:273` |
| A sphere passing between, or carried on the edges of, two parallel static boxes | *present* | generic sphere–box contact | `SizeGrateTests.TheOpeningDecidesPassageAtEachBall`, `AFastOversizeBallDoesNotPassTheBars` |

Counts: 7 present, 0 present-untested, 0 narrower, 0 missing. No element-specific engine code is needed.

**Element dependencies.** Basketball, Bowling ball, Tennis ball and Receiver, all delivered.

### Engine conformance

- **Declaration data only.** One static body of five boxes and one geometry parameter. No sensor, port, callback or engine branch.
- **Generic laws.** Passing and carrying are rigid contact against the declared geometry; nothing reads a part id, so identity cannot select passage.
- **Layers.** Colliders: 5 static boxes (4 tines, 1 head rail). Visuals: tine and rail boxes and a printed gauge mark, none used as a collider. Animation: none; nothing moves any art node during a Run; art and colliders follow `opening` through Build-time parameter bindings, not a run-time driver. Visible = solid: each tine and the head rail has its own collider; the gauge mark is printed flat.
- **One-way flow and typing.** Nothing reads art. `opening` is a typed f32 parameter in metres.
- **Flat state.** 1 static body, 5 box colliders, 0 joints, 0 drives, 0 sensors, 0 domain nodes, 0 stores, 5 collider parameter bindings and 5 presentation parameter bindings.
- **Performance.** Five boxes, the Receiver's count, in place of the eight a grid would need. Static; no per-tick work beyond contact, whose candidates come from ENGINE-SPATIAL-QUERIES. A ball resting on the tines sleeps with its island under ENGINE-ISLANDS-SLEEP's general rule (delivered, `f28772b1`; [Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) and then costs no mechanical solver time; the grate is static and joins no island.
- **Tests are scenarios.** Rows G1 to G11 run the production simulation with delivered balls.

## 4. Sources and legacy

- Requirements row: "Oversized object remains blocked; identity labels do not select passage." No variants.
- Integration task (todo-320): "Sorting depends on observable size, mass or material" ([requirements.md#todo-320](../requirements.md#todo-320)).
- Research row: "Material/size sorter — aperture geometry … physical apertures sort actual bodies; no hidden ID-based routing" (`docs/component-research.md@a6c914e:L82-L82`).

No legacy grate exists. Shared aperture facts:

| # | Fact | Citation | Disposition | Reason |
| --- | --- | --- | --- | --- |
| 1 | Hollow apertures report a minimum clearance that a passing ball must respect (bore ≥ 0.64 m for the 0.65 m tube). | `CuriousContraptions.tests/HollowGeometryTests.cs@a6c914e:L54-L55` | carry forward (pattern) | Aperture pass/fail is clearance against the body's actual radius. |
| 2 | Hollow contact surfaces were proof-graded with maximum surface error bounds. | `CuriousContraptions.tests/HollowGeometryTests.cs@a6c914e:L209-L213` | do not carry forward | Proof-grade certificate; game-grade envelope applies. |

**Files harvested:** `CuriousContraptions.tests/HollowGeometryTests.cs`. Searched with no hit: `parts/`, `engine/`, `content/puzzles.json`, `tools/Campaign`, `reference/` (terms: grate, sieve, sorter, aperture).

## 5. Acceptance outline

Requirement row: [element-058](../requirements.md#element-058).

- **Chrome UI recipe (pending, post-catalogue).** Place a Size grate pitched 10° with its tips low, a Receiver under the slots and a second Receiver beyond the tips; place a Bowling ball and a Basketball above the head end. Verify placement and `opening` from the committed read. Run: the Bowling ball is captured below, the Basketball beyond the tips.

Tests are in `SizeGrateTests` unless named otherwise. "Plane" is the tine-top plane. Stall guards are game seconds converted at the selected cadence.

| Row | Given / when / then | Test | Control | Boundary | Tolerance and stall guard |
| --- | --- | --- | --- | --- | --- |
| G1 | A level grate at the default; a Bowling ball released at rest 0.3 m above the middle slot. Then its centre goes at least 0.5 m below the plane | `TheOpeningDecidesPassageAtEachBall`, `ABallSquareOnABarStaysOnIt` | released over a tine centre line it rests on the flat 0.12 m tine top for 5 s and never passes through the bar | — | 0.5 m is two radii, clear of any resting pose; guard 5 s (free fall takes 0.4 s) |
| G2 | The same release with a Basketball. Then it rests on two tines and never goes below the plane | `TheOpeningDecidesPassageAtEachBall` | G1 | — | centre stays at least 0.10 m above the plane (derived 0.14 m; 0.04 m covers edge-contact slop without admitting a ball that has dropped in); observed for 5 s |
| G3 | Requirement outcome "identity labels do not select passage": two Tennis balls differing only in `radius`, 0.28 and 0.33 m (spheres 0.56 m and 0.66 m across against the 0.62 m opening) | `TheSamePartPassesOrIsCarriedByItsRadiusAlone` | a Bowling ball (other id, 0.28 m) passes like the small Tennis ball | 0.03 m clear per side for the small ball; 0.02 m interference per side for the large ball | as G1 and G2 |
| G4 | `opening` boundaries: 0.52 carries and 0.62 passes the Bowling ball (0.56 m); 0.64 carries and 0.74 passes the Basketball (0.68 m across; its seam is printed) | `TheOpeningDecidesPassageAtEachBall` | each pair is its own control | at least 0.02 m per side against the widest collider, one hundred times the contact allowance (`PhysicalTolerance.ContactSeparationMetres`) | as G1 and G2 |
| G5 | A grate pitched 10°, a Basketball and a Bowling ball released at the head end. Then the Basketball leaves beyond the tips and the Bowling ball ends below the plane before the tips | `APitchedGrateSortsAStream` | level grate: the Basketball stays on it | — | "beyond" is a centre that passes the plane at z beyond the tip (measured 1.47 m against the tip's 1.2 m); guard 15 s (derived roll time about 3 s) |
| G6 | A Basketball arriving on the tines at 8 or 32 m/s does not pass | `AFastOversizeBallDoesNotPassTheBars` | no grate: it crosses the plane | — | centre never below the plane within 3 s |
| G7 | Receiver below: the ball that passes is the captured one | `ThePassedBallIsCapturedBelowAndTheCarriedOneIsNot` | swap the two release points | — | exact: one `Captured` record whose `Other` is the Bowling ball; guard 10 s |
| G8 | Run, Reset, save and load with `opening` 0.5, a carried Bowling ball and a Pool ball that passes | `ResetAndSaveLoadRestoreTheOpeningAndTheBalls`; placed alone it is covered by `CatalogueIntegrationTests.cs:273` | — | — | authored state compared as the generic test does |
| G9 | `opening` below 0.3, above 1.2, missing or non-finite is refused when placed, saved and commanded; 0.3 and 1.2 are admitted | `AnOutOfRangeOpeningAndAnyWireAreRefused` | bounds admitted | one f32 step outside | exact refusal |
| G10 | A connection naming the grate is refused: it has no ports | `AnOutOfRangeOpeningAndAnyWireAreRefused` | — | — | exact refusal |
| G11 | Tines and head rail follow `opening` at 0.3, 0.62 and 1.2; the art matches them at both limits | `TheBarsFollowTheOpening`; `VisibleSolidColliderTests` | — | both limits | positions within 1 mm, far below any ball clearance |

## 6. Open questions

**Resolved**

1. Is `opening` adjustable? Yes, a declared parameter editable in the Workbench unless a level locks it: D11.
2. Should the grate emit a signal? No: D19 (no requirement row or lesson uses one). The map's SignalPropagation family is navigation only: D14. A passage occurrence is the delivered Ball detector's job.
3. Round holes or square openings? Decided now: parallel slots between tines, because a closed cell clogs on the first oversize ball and tines let it roll off (section 2).
4. Fixed bar thickness or uniform scaling with `opening`? Decided now: fixed 0.12 m, the tested Wall minimum, so a small opening does not thin the bars.

**Needs the owner**

None.

## 7. Integration

- **Collaborators.** Basketball, Bowling ball, Tennis ball, Receiver, Ramp, Funnel and Pipe (all delivered). EL-059 and EL-060 share the [sequence-task-371](../requirements.md#sequence-task-371) sorting task; this spec covers its size clause (G3, G5, G7) and needs neither of them.
- **Campaign.** First use levels 91–100, reuse 111–120 and 136–150 (`docs/planning/invest/campaign-reservations.md:75`). Owner decision 24e moves the first use to level **28a** in chapter 3 ([per-level allocation](readiness/campaign-coverage.md#6-per-level-allocation-and-progression-check-owner-decisions-24e-and-24f)).
- **S8.** A lesson that places the grate needs the lesson-fixture story S8 first.

## 8. Delivery

- **Slice shape.** One element, declaration data, art and tests only.
- **Prerequisites.** None open. An element is built once its own engine features are delivered (owner, 24 December 2026).
- **Files.** `elements/SizeGrate/`; `CuriousContraptions.tests/SizeGrateTests.cs`; rows in `VisibleSolidColliderTests`, `PackageRuntimeParityTests` and `WorkshopPhysicsLawTests`; one `CuriousContraptions.slnx` line; the ledger row.
- **Review tier.** Engine tier, with the rest of its batch.
- **Disqualifiers the probe re-checked.** None occurred: a ball on two bar edges comes to rest and sleeps, and nothing struck at up to 32 m/s passes between the bars.

## Package source binding

**Package:** size_grate.
**Named identity:** [EL-058](../invest/named-elements.md#element-058).
**Acceptance:** [element-058](../requirements.md#element-058), [sequence-task-611](../requirements.md#sequence-task-611).
**Decision:** [S367](../invest/scope-corrections.md#s367).
**Mode records:** Configuration=Adjustable.

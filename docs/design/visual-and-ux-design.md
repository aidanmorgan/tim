<a id="visual-ux-design"></a>
# Visual Design & UX Contract

This document defines the **Curious Contraptions** visual, material, animation-ownership, camera/interaction, and mechanism-cue contract, including the owner's **Monument Valley-inspired art direction**. It pairs with [Architecture & Isolation](architecture-and-isolation.md), [Physics Core & SoA Execution](physics-core-and-soa.md), and [Animation Engine & Instanced Rendering](animation-and-rendering.md). Live backlog tracking lives in [TODO](../../TODO.md).

> **Progressive Disclosure Guide:**
> - **Level 1 (§1–§2):** Parallel presentation invariants, Monument Valley-inspired art direction, & `.tscn` technical art standards.
> - **Level 2 (§3–§5):** Colour system, part palette, materials, lighting, typography, & vector SVG icon system.
> - **Level 3 (§6–§7):** Camera controls, three-plane dashed projections, contextual gizmos, & placement assistance presentation.
> - **Level 4 (§8–§10):** Element-by-element visual & motion feedback contracts, optics conventions, & preservation checklist.

---

## 1. Presentation Architecture & Ownership Invariants

Three concurrent contexts execute with strictly one-way data flow (`physics > animation >= renderer`), zero element-specific solver or animation scripts, and one authoritative mechanism per concept:

| Execution Context | Exclusive Responsibility | Cadence |
| :--- | :--- | :--- |
| **Dedicated Simulation Worker (`CuriousContraptions.Simulation`)** | Full-AOT `WasmEnableThreads` + `wasm-simd128` `f32` SoA engine: Dual Quad-BVH, one row table solved per island in Push, Relax, PostBounce and Kick passes, closed-form analytic & hollow SDF manifolds, multi-domain networks, and `EventRing` / tick-ring publication (`ENGINE-ONE-WAY-INSTALL`) | Fixed **480 Hz** substeps (`60`/`120`/`240 Hz` commits) |
| **Independent Animation Worker (`CuriousContraptions.Animation.Worker`)** | Declarative cosmetic evaluators (`Clip`, `ExponentialFollow`, `Impulses`, `Oscillation`, `Wavefront`), single-scalar `AnimationProperty.UniformScale` mapped to declared axes (`PresentationProperty.UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ`), event cues, and single batched pulse output (`schemas/workshop_wire.fbs`) | **60 Hz** independent worker |
| **Browser Main Thread & Renderer (`CuriousContraptions.web`)** | Input, preview ghosts, `BindingDescriptorId` asset ownership, display interpolation (tick ring), and universal **WebGL 2 (`drawElementsInstanced`) / WebGPU (`drawIndexed`)** GPU-instanced draw batches (`ENGINE-INSTANCED-RENDERING`) | Display-paced **30–144 Hz** |

<a id="zero-element-assumptions-design"></a>
### Zero Element Assumptions & Generic Combination Support
- The visual and interaction layer makes **zero assumptions** about which puzzle elements exist or have been loaded and supports arbitrary combinations via universal manifolds, contact materials, and package-local typed ports (`PortId`).
- Input and construction emit typed intent commands through `WorkshopCommandRouter`, showing 50% translucent previews until acknowledged and surfacing contextual status messages for rejections.
- Render geometry stays strictly separated from physics proxies (`col_*`), while shared package declarations keep both aligned across placement, quintic assistance blends, and `Reset`.
- Mutable presentation properties obey **strictly one writer** per `(TargetNode, PresentationProperty)`. Reset and generation transitions cancel pending cosmetic tracks and restore exact authored baselines cleanly.

<a id="independent-animation-ownership"></a>
### Independent Animation Ownership
All cosmetic motion (button presses, indicator lamps, switch latches, clapper swings, cannon inner-sleeve recoil, pinball ring pulses, translucent acoustic `Wavefront` rings) evaluates declaratively inside the **60 Hz Animation Worker** from committed physical observables or discrete `EventRing` occurrences ([Animation Engine](animation-and-rendering.md))—never on the physics worker or through per-part scripts. Contact-bearing moving geometry (shafts, paddles, gates, springboards, lever beams, windmill blades) follows committed physical poses, with purely decorative child offsets composed downstream at display time.

---

## 2. Art Direction & Technical Art Pipeline

<a id="art-direction--monument-valley-inspired"></a>
### Art Direction — Monument Valley-Inspired
Use [Monument Valley's official visual reference](https://www.monumentvalleygame.com/mv1) as inspiration for an original, calm, sculptural toy diorama, strictly preserving Curious Contraptions' established palette and free camera orbit:
- Compose levels as spacious orthographic dioramas with clean architectural masses, readable silhouettes, chamfered primitive forms, and matte ceramic/plaster housings.
- Keep smooth arches and transparent collars/windows on tubes; sculpted dials on timers; quiet luminous beams and framed optical stands; clearly visible moving rotors, pulleys, and helices inside mechanisms.
- Use soft warm directional illumination and gentle grounding shadows—never harsh chrome, gritty noise textures, heavy bloom, CAD grids, opaque enclosing walls, or dense permanent inspector panels.
- Pair every signal cue with non-colour indicators (shape, printed icons, bars, needles, or physical travel).

<a id="technical-art-pipeline"></a>
### Technical Art Pipeline — Element `.tscn` Scene Standards

Every puzzle element is authored exclusively as an isolated package (`elements/<Name>/`) containing its declaration (`IPuzzleElementDeclaration`), `icon.svg`, and Godot **`.tscn` scene** (never procedural C# element meshes or closed part enums):

1. **Scale & Axes:** `1 unit = 1 metre`, Godot `+Y` up.
2. **Visual Hierarchy (`Visual/`):** Clean sculpted geometry using PBR `StandardMaterial3D` resources (matte non-metallic surfaces: `metallic = 0.0`, `roughness = 0.48`, subtle gold accents `metallic = 0.8–1.0`) matching the canonical colour table (§3), classified by build validation as solid, hollow, arc chord, or decorative (`ENGINE-ART-SOLIDITY`). Surface markings (printed faces, icons, and a ball's seam or stripe) are cosmetic, not physical: they are printed flush, within `0.5 mm` of the surface they mark, and have no collider (the Basketball's seam, owner ruling of 16 December 2026; the Tennis ball's, owner decision 24i). A raised feature that the owner or the element spec declares physical is solid art with its collider, such as the Baseball's band, by the owner's choice of 21–22 November 2026.
3. **Co-Located Collision Proxies (`col_*` / `CollisionShape3D`):** Non-rendering physics proxy nodes sitting directly beneath the scene root or a moving `Visual…` body branch (no `Collision/` wrapper group; visible art nodes never serve as collider proxies):
   - Solid primitives: `col_box`, `col_sphere`, `col_cylinder`, and extruded convex profiles (`ENGINE-PROFILE-COLLIDER`); `col_capsule` and unprofiled `col_hull` refuse at bundle time.
   - Hollow SDFs: `col_*` `MeshInstance3D` nodes carrying `metadata/wall_thickness` and `metadata/sweep_degrees` ([Hollow SDF Geometry](hollow-sdf-geometry.md#declaration-data)).
4. **Socket Locator Empties (`Loc_Port_<Id>`):** Empty 3D nodes named `Loc_Port_<Socket>` (including port pitch/engagement metadata) childed directly to their owning body node (`Body = 0` root or articulated child body root). Snap sockets and immersed ports have their own locators, `Loc_Socket_<Id>` (with `metadata/bore_radius`) and `Loc_Immersed_<Id>`. `tools/BundleElements` (`PackageValidator`) fails the build immediately on any name, parent, or anchor mismatch.
5. **Articulated Sub-Assemblies:** Moving pistons, blades, lever arms, and shafts live in dedicated child scene branches pairing visual meshes, `col_*` proxies, and child `Loc_Port_*` empties so live cable/belt/chain/rope `SocketWorld` anchors track physical motion automatically.

---

## 3. Colour System, Catalog Identity & Materials

<a id="colour-system"></a>
### Colour System
Values below are authored linear/sRGB source colours before lighting and display conversion (`RGBA` when 8 digits):

| Role | Source Colour |
| :--- | :--- |
| Sky / background | `#91cbed` |
| Workbench base / deck / corner studs | `#b77c42` / `#ead39b` / `#9c743f` |
| Primary button / icon ink | `#293954` |
| Default dark label ink / secondary label ink | `#25344b` / `#48556a` |
| Positive / build / hint text | `#326537` |
| Panel fill / border | `#fff8e9eb` / `#c5bca8` |
| Level selector fill | `#eee5cc` |
| Action button normal / hover / pressed | `#ffffff00` / `#fff4d8` / `#cbbd9b` |
| Primary Run button normal / hover / pressed | `#f7cb52` / `#ffe38a` / `#dbae38` |
| Shared style fallback border | `#867961` |
| Selection ring | `#efffbd` |
| Generic activation links | `#e8b764` |
| Gizmo X / Y / Z | coral `#de7058` / green `#62aa78` / blue `#5b9cdb` |
| Floor / back / side dashed projection outlines | ochre `#a5823b` / blue `#527c98` / terracotta `#a96f5c` |
| Condition cue: idle / not enough or blocked / met / drive working | slate `#556573` / ochre `#e8b764` / green `#4aab94` / cyan `#66b8c9` |

**Condition cues.** This rule covers every cue that has a "not enough", "not yet" or "blocked" state. Grey means idle or nothing there; ochre means not enough, not yet or blocked; green means the condition is met, on the Pressure plate, Weight tray and Delay box. The Powered gate and Linear pusher have no "met" colour: cyan says that they have power and are working, because a drive can have power and still not arrive (a weak battery leaves the gate shut). Gold must not stand for "met" beside ochre, because the workshop's light makes the two look the same.

**Two-state cues.** A cue that is only off or on goes from slate to gold: the Pool pocket's rim, the Counter and plain lamps. The Receiver keeps its own colours, given in its row below.

<a id="dynamic-part-discovery-and-catalog-palette"></a>
### Dynamic Part Discovery & Catalog Palette
The parts list builds its rows once for an inventory: that of the free workshop or of the chosen lesson. While the player builds, runs and resets, only a row's count and whether it can be chosen change. The player can move through the rows with the keyboard, and Enter chooses the outlined part. Space is the key for Run and Reset alone and presses no button. Placing the part takes the keyboard from the list. A row pressed with the mouse or a finger does not keep the keyboard, so Enter never takes a part in hand without an outline.

At build time `tools/BundleElements` discovers every `elements/<Name>/` package, bakes scene colliders and socket anchors into `elements/elements.bundle.json`, and start-up `PartRegistry.Load()` materializes strongly typed `PartId` records and dynamic Free Workshop / puzzle palettes sorted by declared palette order. Package housings/faces/collars use part-body cream `#fff8e9`, bases dark slate, metal accents pale grey, and functional cues gold or pale green alongside these canonical part identities:

| Part | RGB | Approximate Hex |
| :--- | :--- | :--- |
| Ball / Flashlight / Spring | `0.96, 0.49, 0.22` / `0.96, 0.70, 0.33` | `#f57d38` / `#f5b354` |
| Bowling ball / Weight / Solar panel | `0.27, 0.39, 0.61` | `#45639c` |
| Tennis ball | `0.72, 0.86, 0.35` | `#b8db59` |
| Balloon | `0.93, 0.39, 0.47` | `#ed6378` |
| Ramp / Physical wall | `0.76, 0.56, 0.32` | `#c28f52` |
| Basket | `0.29, 0.67, 0.58` | `#4aab94` |
| Fan / Electric motor / Clear pipe | `0.40, 0.72, 0.79` (`pipe alpha 0.16`) | `#66b8c9` |
| Switch | `0.94, 0.43, 0.33` | `#f06e54` |
| Domino | `0.91, 0.83, 0.65` | `#e8d4a6` |
| Lamp | `0.98, 0.86, 0.51` | `#fadb82` |
| Conveyor / Delay box / Reverse transmission / Pulley | `0.84, 0.61, 0.28` | `#d69c47` |
| Pinball bumper / Battery | `0.87, 0.44, 0.35` | `#de7059` |

### Workbench, Geometry Fidelity & Lighting
- **Workbench:** A deck (`16.8 × 0.06 × 9.8 m`, top at `Y = -0.46`, `#ead39b`) lies on a wooden base (`17 × 0.35 × 10 m`, `#b77c42`), which it touches and which stands out `0.1 m` on every side; four studs (radius `0.09 m`, `#9c743f`) sit at `(±8, -0.43, ±4.5)`. All six are solid exactly where they are drawn, and nothing else is: one list, `WorkbenchSolids`, gives both the picture and the colliders. What passes the edge tips over it, falls to the [edge of the world](physics-core-and-soa.md#game-grade-envelope) and rests there out of sight until Reset. Parts are placed within `±7 m` and `±4 m`, clear of the rim.
- **Mesh Segments:** Default spheres `24 × 12` rings, cylinders `24` radial segments, tori `32 × 8` (`64 × 16` for hollow collider-matched meshes satisfying the `<= 5 mm` chord error bound).
- **Lighting:** Linear tone mapping; ambient `#fff5dd` (`0.65`), directional key `#fff0d6` (`1.3`, rotation `(-38°, -28°, 0°)` casting soft grounding shadows), cool fill `#b7ddea` (`0.45`, rotation `(-10°, 145°, 0°)`).

---

## 4. Typography & Surface Hierarchy

Minimal, generous HUD framing (`system-ui, -apple-system, sans-serif`) at the `1440 × 900` reference canvas (scaled uniformly via `min(w/1440, h/900)`):
- Small title at top left (`18 px` uppercase), section headers (`11 px`), level selector & drawer headings (`16 px`), inventory rows (`14 px`), secondary help (`13 px`), bottom status line (`12 px`).
- While a run stays [clearly below full speed](worker-transport-and-lifecycle.md#lost-time), one quiet line stands above the main actions: "Running slowly: this device needs more time for this machine." (`12 px`, muted, no panel). It takes no clicks. On a small screen it keeps its letter size, sharp, where the rest of the interface shrinks. It never lies across the parts list, the main actions or the status line: where the room beside the list is too narrow, on a page `412 px` wide, it breaks into more lines and grows upwards.
- Panel radius `10 px`, `1 px` border, `16 × 12 px` padding, `10 px` vertical spacing; ordinary action buttons `>= 40 × 40`, top goal/menu buttons `>= 44 × 44`, primary Run `>= 56 × 48` (borderless states, zero drop shadow).
- "SOLVED!" stands beside the level picker, between it and the Goal button and clear of both at every window size.
- The parts panel is `220 px` wide whatever it shows. A setting stands under its own name, and a long name or button label wraps to a second line instead of widening the panel over the bench.
- A refused edit (placing, moving, turning, sizing, connecting) says why in plain words beside the pointer and on the status line, and names both parts when one would overlap another. The next press or key puts the words beside the pointer away; on the status line they stand until something newer is said or a change is accepted.
- During a run the status line says once of each loose part that has fallen wholly below the bench: "The Basketball fell off the bench." It uses the part's name in the parts list. The run goes on. A part that hangs over the edge by a rope or belt from one that has not fallen is not named; of several parts the last stands; the words of a refusal stay until the next press, and the fall is told after them; while a press waits for its answer no fall is told, so that the answer does not write over it; once the goal is reached nothing more is said.
- Keep goal/introduction panels collapsed initially; show long explanations only on explicit help requests (ordinary toolbar controls suppress hover tooltip noise).

---

## 5. Icons (`assets/icons/`)

All buttons render sharp SVG-derived vector icons (never Unicode emoji or icon fonts), preserving Lucide/Feather MIT/ISC attribution in [assets/icons/LICENSE.txt](../../assets/icons/LICENSE.txt):
- Toolbar SVGs: `24 × 24` viewBox, `#293954` stroke, `2.0` round caps/joins (custom part/move/front/cube pictograms: `1.7` stroke rasterised at `2×`), displayed at `<= 20 px` (`64 × 40` paired source/target selector buttons `42 px` combined width).
- Each inventory row combines its part pictogram, label, and count inside a single accessible click target, scrolling overflow smoothly and disabling exhausted items. In this list and in the menu a finger is given 24 units to stray. Lifted before that it taps what it landed on, if that still stands there; the first tap on a list that still glides only stops it. Rested for 0.4 s on an arrow of a number field it steps the number that way, ten times a second, wherever it slips, until it lifts; resting on anything else decides nothing. Strayed further up or down it scrolls, whatever it landed on, and presses, sets and focuses nothing. Strayed further sideways it does nothing, except that it moves a slider it landed on. The Lift button keeps its drag from the start, and mouse, wheel and scroll bar act as on any list.

---

<a id="interaction-and-spatial-clarity"></a>
## 6. Camera, Projections & Contextual Manipulation

- **Opening view (owner, 24 December 2026):** "Everything should open in the angled 3d view". The whole bench top is in sight, clear of the parts panel, the level picker and the Run row. The front view is an option the player chooses and is never remembered. The depth in use starts at 0 on every change of level. It follows a part that the player chooses, and after each accepted change the one part that the change touched, so the front view shows that part solid and a click takes it: when the player placed or moved the part, only if the part is new or its depth changed; after Undo, the part that was put back, whatever changed about it. A turn, a lift or a move aside leaves the depth that the player picked, and so does a change that touches several parts or none. "Move selected here" says so when the part is already at the depth in use.
- **Orthographic Camera:** Looks at `(0, 1.9, 0)` at distance `26`, azimuth `0.6 rad`, elevation `0.48 rad`, orthographic size `16.6` (larger in windows narrower than 1.6:1), the bench set `13.55%` of the size to the right of the middle, clear of the parts panel; zoom clamped to `8–22`. The front view looks at `(0, 3.6, 0)` with size `13.8`. Right-drag orbits; WASD translates/strafes along current ground heading; `Q`/`E` orbits at `1.2 rad/s` (never rotates parts). Menu includes 45° step turns, Reset camera, and Advanced Front View (fading non-active depth layers to 75% transparency with `Page Up`/`Page Down` layer stepping).
- **Placement Preview:** Selecting an inventory part spawns a **50% translucent ghost** where a click would put the part (`0.1` grid snap), without consuming inventory or affecting physics; `Cancel`/`Undo`/`Reset` stay predictable.
- **Putting a part down:** In the angled view a new or dragged part stands on what lies under the pointer: the bench top or the top of another part. A pointer on a part's side means the place at that part's foot, on the side the player sees and clear of everything that sticks out there. A part never climbs onto something the pointer is not on: where the place is taken it moves to the nearest free place on the same surface, at most 2.5 m aside, or the game says that there is no room. Beside a part, the places on the side pointed at come first, and a place behind it only when that side is full. The place pointed at counts as free when the drawn shapes fit there, also inside or under a hollow part, and the place where a dragged part already stands always counts as free. A part's moving pieces count as they stand at the start of a Run. A part that would reach past the bench is moved inside, and one near an open mouth joins it. A part rises at most 0.25 m above the point pointed at to stand clear, as on a slope; where it must rise further there is no room. From there it sinks straight down until one of its shapes touches something, so nothing is put down hanging in the air. The same way down tells how high a part on the bench is held: a part that touches what is below it stands, also at the end of a Wall or on a rim, and a drag puts it down standing; a part that a player lifted keeps its height through the drag. A dragged part starts from where it stands and moves only when the pointer moves. A small drag, by mouse or finger, is a nudge: the part stays on the surface it stands on, because what lies beside it in the picture may stand metres before it. With the pointer past the edge of that surface, however far that is on a small or zoomed-out page, the part goes to the free place on it that is nearest to the pointer, and stays where it stands only when there is no other; it never falls to a lower one. Nearest is what the player sees: the spot of the part that was grabbed stays as close under the pointer in the picture as a free place on that surface allows, to within one grid cell. Where that surface has a gap, a notch or something standing on it, the part stays on its side until a place on the other side is nearer, and then goes over in one step. Back within the few pixels that begin a drag, it is back at its start. The nudge ends when the pointer has once been both 24 page pixels from where it was pressed and more than 0.3 m from the part's foot, on the level of the foot. After that the pointer decides for the rest of the drag, also when it comes back; another part that hid the foot counts only after the pointer has left that part. The height control holds the part above that place. While the game still looks for a free place, the preview or the dragged part stays at its last place. A pointer that moves on does not start the search anew: the game finishes the one under way, then takes the newest place. Without an answer for 0.2 s the part goes with the pointer in a much paler look, so that it never seems stuck; pale means "not judged yet", never "free". The pale look is drawn at 20 % of the part's own opacity, by its materials, and goes back to the part's own look completely. A click or a release always gets the answer for its own place. Where that takes more than a moment, the part stands pale at the place of the click or the release until the answer comes; the game takes no other change of the bench meanwhile, and says so to whoever asks for one; no button goes grey for it. While the game looks for the place, Escape, Cancel and Reset give the part up; nothing else does, and the player can turn the view meanwhile. While the machine then checks the change, the same words answer every control that needs a settled bench, Reset too. A drag, a lift or a handle whose release the browser loses is given up too, when the window loses the focus or at the next press. A release commits only a place at which the player saw the part standing as judged, or the free place found for that pointer. If the part was shown pale and there is no room at the pointer, it goes back to its start, with the reason in the hint. A button, a change of the view or a choice of another part that ends a drag puts the part back too. A click never does nothing: it puts the part down, or says why beside the pointer. In the front view the pointer is the part's centre at the chosen depth, and a part whose place would lie below the bench top stands on it, by click and by drag. The whole part counts for this and for the bench's edges: in its own size, and with its moving pieces. Every part can be stood on the bench by a click, a drag, its height arrow and the button ↓.
- **Three-Plane Dashed Projections (Build Mode Only):** Every part and preview projects unfilled dashed bounds (`0.22 m` dash interval, `60%` drawn; `20%` darker when selected) onto transparent planes (`Floor Y = -0.42`, `Back Z = -4.65`, `Side X = -7.65`) and hides automatically during `Run`.
- **Contextual World-Axis Gizmo & Resizing:** Single drawer switch selects Move (arrows) or Rotate (rings + sphere handles), plus local-axis square Resize handles only when a selected part supports resizing (`Wall`: `W 0.4–8`, `H 0.4–6`, `T 0.12–2 m`; `Clear Pipe`: `L 1–8 m` at constant `1.3` bore). Screen radius `>= 65 px`, handle grab radius `18 px` (rings `9 px`), active handle `1.4×` / ring `+35%` lightness, priority `10` depth-test off, `Shift` snaps `15°` / `0.1 m`, `Escape` cancels, and each completed drag records one atomic Undo step. Hidden on fixed fixtures and during `Run`.
- **Wiring & Sockets:** Contextual wiring connects compatible port locators (`Loc_Port_<Id>` / `SocketWorld`), highlighting valid targets and offering paired icon choices whenever multiple compatible ports exist—never guessing silently.
- **Presses During a Run:** Presses that command the machine (Pause, Resume, Step, a Cut, a changed control) wait in one line while an earlier one has no answer, and are done first in, first out. Each is sent in its turn, and the machine, not the page's last picture, decides whether it still changes something; if not, the player is told nothing. The words of any other refusal stand until the line is empty. A newer value replaces the value of the same control only when that is the last in the line; Reset empties the line and goes next. When a Run is refused, every press that waits behind it goes with it, a Reset too, and the player can build at once. A waiting button looks pressed and a waiting control of the selected part reads "queued". All are taken from the press on Run, before the machine is drawn or its start is answered, until Reset is asked or the Run ends; otherwise they are off. From the press on Run the Run button and Space are the way back to building.
- **Difficulty Assistance Blend:** Author-declared quintic `6t⁵ − 15t⁴ + 10t³` placement transitions at `Run` (`0.1 s` min duration, `0` on `Precise`) move visual and collider poses identically without player-facing nudge menus.

---

<a id="motion-and-state-feedback"></a>
## 7. Mechanism Motion & State Feedback Contracts

Physical laws live in [Requirements](../planning/requirements.md) and [Physics Core](physics-core-and-soa.md); visual state rules per element appear below:

| Element | Required Presentation & State Cue Behaviour |
| :--- | :--- |
| **Battery / Power** | Coral/cream/navy housing, gold terminal + navy `+`; cable endpoints track `Loc_Port_*` anchors smoothly. |
| **Electric motor** | Cylindrical housing on navy base, cream rotor wheel + gold index bar following committed physical spin/coast-down, and on-body supply lamp; finite torque governs connected mechanisms. |
| **Fan** | Active rotor turns around local `+X` (`18 rad/s`) following committed angular velocity. |
| **Conveyor** | `DrivenSurface` shaft drives ten wrapping treads, pulleys, and gold direction arrow strictly from solved shaft speed; unconnected belts stay motionless. |
| **Domino** | Renders committed toppling rigid-body pose and orientation trigger state faithfully. |
| **Impact switch** | Button geometry stays rigid to match fixed collider; latch transitions ease button colour to pale green `#bff5b0` over `0.16 s`, passing electricity only when upstream supply exists. |
| **Signal lamp** | Active bulb transitions slate `#556573` → `#fff0a5` with emission `#e9b24c` over `0.16 s`. |
| **Receiver (Basket)** | Slate rim `#556573` scales with authored capture margin and illuminates white when latched. The rest colour is dark because the workshop's light draws a pale one as white. |
| **Reverse transmission** | Two ochre wheels with navy/gold indices counter-rotate at `-1` ratio strictly matching solved shafts; clockwise defined from marked local `+Z` face invariant to placement rotation. |
| **Mechanical link** | Taut closed navy twin strands + gold witness markers track dynamic wheel sockets; thin non-solid strand stays visually distinct from solid `Drive belt`/`Drive chain` materials (`ENGINE-CONNECTION-MATERIALS`). |
| **Activation links** | Two gold segments with `0.5 m` midpoint sag; no flowing current pulses. |
| **Delay box** | Ochre box, cream 12-mark dial, navy sweep hand completing one clockwise turn per countdown, slate (ready) → ochre (counting) → green `#4aab94` (finished) lamp; opposite-side sockets. |
| **Flashlight & Solar panel** | Gold torch body with cream lens collar, depressing button, and 4-shell translucent `15°` fading beam cone clipped by shared spatial rays; blue 9-cell solar panel with 4 gold power marks. |
| **Rope systems** | Size-graded blue weights, ochre pulleys turning with travel, taut straight / slack curved spans, solid collision-matched `ConnectionMaterial` strands (dashed while unattached), and non-solid `ThinString`/thin wires distinguished visually. |
| **Clear pipe, Bends & Funnel** | Transparent cyan shell (non-shadow-casting, optically transmissive), opaque cream collars (`1.3` bore, `2.4` bend radius, `2×` funnel inlet), interactive length resize (`Clear pipe`) and `0.45 m` / `20°` snapped mouth alignment. |

### <a id="optical-logic-gates"></a>Optical Logic Gates
Cyan cube + navy foot with flush cream-rimmed left/top control lenses (1/2 bars), front gold carrier inlet, right gold outlet, and flush `4`-row truth print. Control lenses absorb light without injecting energy; outlet illuminates solely when a real carrier beam exits.

### <a id="supplied-electrical-logic"></a>Supplied Electrical Logic
Both/OR/XOR/NOR/NAND gates, Hold Timer, and Set/Reset Latch print operation glyphs/truth rows flush (`0.25 mm` offset, max `0.5 mm` above cream face). Separate lower supply sockets power output without acting as a third logic input. Hold timer drains a gold bar across its navy track (`2 s` default); State Latch eases its rocker (`Set` filled bar vs `Reset` hollow ring, Reset dominant).

### <a id="sound-speaker"></a>Sound Speaker & <a id="sound-meter"></a>Sound Meter
Cream speaker cabinet (1/2/3 tone bars for Low/Mid/High) eases diaphragm push once per emission, emitting subtle fading translucent `Wavefront` rings useful even when muted. Cyan sound meter displays a gold needle (`ExponentialFollow` on received acoustic intensity even unpowered) and a distinct supplied output lamp; opaque walls block meter reception independently of visual wave fades.

### Impact Bell & Wind Chimes
Gold crown bell with short cyan clapper (swinging without clipping shell, repeat hits blend smoothly without snapping) and expanding translucent 3-plane wavefronts; Wind Chimes animate four gold tubes + cyan diamond sail + clapper cohesively with fading 3-plane wavefronts.

### Windmill & Bellows
Windmill pitches four cyan gold-tipped vanes inside a cream guard with physical collision blades, exposed side pulley, and faithful signed spin-up/reversal/coast-down. Bellows compress physical top press plate + accordion folds together smoothly under load and refill silently when released.

### <a id="electrically-controlled-clutch"></a>Electrically Controlled Clutch
Cream bearing blocks/pulleys with independent input/output spokes, sliding gold coupling plates following solved closing fraction, and slate/cyan/gold status lamp; open state allows spinning input with stationary output, and supply loss decouples torque immediately.

### <a id="electric-linear-pusher"></a>Electric Linear Pusher
Cream barrel, gold rod, cream spherical head + cyan ring, travel marks, lower command/supply vs upper limit-switch sockets, and slate (held)/cyan (free move)/ochre (blocked/conflict) lamp. Self-locking brake holds extension cleanly upon power loss without spring return or clipping obstructions.

### <a id="mechanical-work-feedback"></a>Mechanical Work Feedback
Bounded torque/work budgets drive motors, windmills, and finite-mass conveyor rollers strictly from physical network equilibrium, coasting smoothly on stored inertia when supply disconnects without permanent torque overlay panels.

### <a id="latched-wound-spring-launcher"></a>Latched Wound-Spring Launcher
Cream rails, moving plunger, transparent cyan guide, silver helix, five quadratic-scale travel marks, and gold latch eased cleanly (`-0.65 rad` at `8 rad/s`, resetting smoothly on rearm without driving physics). Preserves [source launcher contracts](../planning/requirements.md#todo-085).

### <a id="passive-trampoline"></a>Passive Trampoline & <a id="impact-lever--initial-implementation"></a><a id="impact-lever"></a>Impact Lever & Powered Gate
Trampoline deforms its cyan mesh smoothly across off-centre `CompliantSurface` deflections beneath contacting spheres while matching [Springboard compliance](constraints-drives-and-transmissions.md#chrome-observable-acceptance-cat-062). Impact Lever tracks hinge pose truthfully across beam stops, pivot, and tie sockets. Powered Gate retracts its gold shutter along `+Y` via bounded drive torque, halting cleanly against any obstructing ball; its lamp is slate without power, cyan `#66b8c9` with power (open or not) and ochre when blocked. Ball Detector pulses its indicator on directional aperture passages without visible beams or blocking apertures. Pinball Bumper stands flat as a round body in layers, like the real one: a thin dark foot, a wide cream skirt, a dark kick ring round a narrower cream post, a clear gap, and a wide coral dome with pale rays and a yellow button, so that a ball rolling in meets the ring and goes back level, and one on the dome rolls off. It expands its kick ring up to `+24%` over `0.32 s` using superposed non-resetting impulses while static colliders stay fixed. Repeating Clock swings its pendulum once per powered interval without an immediate startup pulse. Counter fills `1–9` grid dots toward its authored target, holding electrical contact until `Reset`. Pressure Plate lights corner studs slate → ochre (underweight) → green `#4aab94` (`Loaded`) strictly at its fixed static collider height.

### <a id="reloadable-toy-cannon"></a>Reloadable Toy Cannon
Fixed navy base, cream breech/collars, transparent cyan jacket, charge bar, and ready flag. Accepted shots trigger quintic recoil on the `#556573` inner sleeve (`0.08 s` back, `0.45 s` return, smoothly saturating below `0.16 m`) strictly within the jacket annulus without changing bore geometry or adding projectile impulse; rejected shots stay still.

### <a id="beam-shutter-addition--27-september-2026"></a>Beam Shutter
Standalone gold blade with cream stripes inside navy frame/rails, translating smoothly along `+Y` identically between visual and collision/optical OBB while stopping cleanly on obstructions.

### <a id="colour-optics-addition--27-september-2026"></a><a id="combiner-and-mixed-channel-receivers--27-september-2026"></a>Laser, Filter, Mirror, Splitter, Combiner & Receivers
- **Laser Emitter:** Ochre body, coloured collar + 1/2/3 bar markings matching receiver faces, quiet narrow cream/tinted beam terminated strictly at first opaque surface or finite range (`<= 16 m`).
- **Filter, Splitter & Mirror:** Translucent RGB filter frames (`#de7058`/`#62aa78`/`#5b9cdb`) with 1/2/3 bars; 50/50 beam splitter pane revealing selected faint build previews without activating receivers; circular front-face mirror revealing single selected aim ray.
- **Combiner & Receivers:** Chunky cyan combiner with three 1/2/3-bar inputs feeding one shared beam renderer mixing overlapping co-directed channels (`R+G` gold `#f7cb52`, `G+B` cyan `#66b8c9`, `R+B` pink `#ed6378`, `R+G+B` cream); selective/mixed receivers display grouped bar rows separately from their slate-to-gold eased activation disc.

---

## 8. Preservation Checklist Before Accepting Visual Changes

1. Inspect at `1440 × 900` in Building and Running modes with selected part, preview, all gizmo axes, open menu, and dense puzzle scene, verifying desktop and mobile viewports.
2. Verify sky/wood/cream/navy/gold hierarchy, Monument Valley sculptural proportions, non-shadow three-plane projections, real directional grounding shadows, and real exported SVG icon rasterization.
3. Verify contextual drawer disclosures, default collapsed goal/help panels, silent button hover (no intrusive tooltips), and uninterrupted keyboard Run/Reset shortcuts (`Space`).
4. Confirm move/rotate/resize/`Shift`/`Escape`/`Undo`/`Run`/`Reset` and active mechanism motions leave authoritative simulation outcomes invariant whether cosmetics run or pause.

Navigation source references: [Workshop UI](../../ui/Workshop.cs), [Guidance](../../ui/WorkshopGuidance.cs), [Icons](../../ui/WorkshopIcons.cs), [Rotation Gizmo](../../ui/RotationGizmo.cs), [Placement Shadows](../../ui/PlacementShadows.cs), [Selection & Presentation](../../engine/MachinePart.cs), [Workbench](../../engine/Workbench.cs), [Visual Bindings](../../engine/WorkshopVisualBinding.cs), [Element Packages](../../elements), and [Project Settings](../../project.godot).

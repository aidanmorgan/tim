# Element Packages, `.tscn` Scenes & Compile-Time Bundle

This document defines the **single mechanism by which puzzle elements and connection materials enter the game engine**: isolated declaration packages (`elements/<Name>/`), Godot `.tscn` scenes with explicit collision proxies and `Loc_Port_<Id>`, `Loc_Socket_<Id>` and `Loc_Immersed_<Id>` locators, build-time bundle generation (`tools/BundleElements`), start-up loading (`PartRegistry`), parameter-bound frames/parts/values, and multi-domain port compatibility.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Isolated package anatomy and zero-element-assumption guarantees.
> - **Level 2 (§2):** Build-time element bundle compilation & start-up loading (`PartRegistry`).
> - **Level 3 (§3–§4):** Godot `.tscn` scene & `Loc_Port_<Id>` / `SocketWorld` contracts, parameter/choice bindings, connection materials, and version-free bundle JSON schema.
> - **Level 4 (§5–§6):** Ten declarative record families and strict multi-domain port compatibility rules.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Scene Graph & Compilation](scene-graph-and-compilation.md), [Visual & UX Design](visual-and-ux-design.md).

---

<a id="zero-element-assumptions"></a>
<a id="zero-element-assumptions-contract"></a>
<a id="general-data-driven-engines"></a>
## 1. Isolated Element Package Principles

Every puzzle element (`CAT-001`–`072`, `EL-001`–`242`, `TH-01`–`37`, `RAD-01`–`22`, `GAP-01`–`09`) is **pure declaration data** inside its own `elements/<Name>/` directory:
1. **Contract-Only Dependencies:** References only `CuriousContraptions.Abstractions` and the domain Abstractions it requires (`Mechanical`, `Electrical`, `Fluid`, `Signal`, etc.), never engine internals (`CuriousContraptions.Core`, `engine/`) or sibling packages.
2. **Extensible Identity:** Elements are keyed at runtime strictly by bundle-issued strongly typed `PartId` records—never closed part enums or hardcoded element constants.
3. **Package-Local Typed Ports & Snap Sockets:** Port identities (`PortId`) are package-local and strongly typed, decoupled from closed domain, direction, and role enums so an element may declare multiple independent ports of the same role bound explicitly to local capabilities/coordinates. Snap sockets declare an explicit list (`1..8` sockets per part, outlets included, each with a package-local id, joinable or non-joinable outlet, its own capture distance and angle, and a `Loc_Socket_<Id>` locator with the bore radius). Immersed ports are a separate capability with their own non-empty list and `Loc_Immersed_<Id>` locators; a part may declare snap sockets, immersed ports or both. A socket's offset may follow a declared parameter. A pair joins within the smaller capture distance and angle of its two sockets, and an outlet never snaps.
4. **List-Valued Capabilities & Sparse Ownership (`ENGINE-CAPABILITY-INSTANCES`):** Compliant surfaces, residence sensors, planar guides, electrical/signal nodes, and stores declare list-valued definitions with explicit package-local IDs and runtime-sparse interaction storage—never fixed singular slots or product-named variants.
5. **Declarative-Only Payloads:** Package definitions implement `IPuzzleElementDeclaration` (and domain capability interfaces) with immutable `f32` scalars/vectors, local indices, and declared `TargetMask` / `TargetSelector` participation policies—never delegates, callbacks, expression strings, or per-element tick hooks.

---

<a id="element-packages-and-bundle"></a>
<a id="element-bundle-loading-contract"></a>
## 2. Element Bundle Compilation & Loading (`tools/BundleElements` → `PartRegistry`)

There is **one** catalogue authority from build time through runtime UI discovery:

1. **Build-Time Discovery (`tools/BundleElements`):** An MSBuild build step discovers `elements/*/*.csproj`, inspects every `IPuzzleElementDeclaration`, extracts `.tscn` collision proxies and snap-socket locators, validates `Loc_Port_*` port locators (`SceneGeometryExtractor.cs` / `PackageValidator.cs` / `BundleGenerator.cs`), validates parameter bindings, connection materials, and excluded option combinations, and emits one validated bundle (`elements/elements.bundle.json`).
2. **Build-Time Failure Semantics:** The build fails immediately—naming the offending package and field—on duplicate canonical IDs, missing `.tscn` proxy nodes, visible art used as a collider proxy, body/collider mismatches, unanchored or mismatched `Loc_Port_*` nodes, a snap socket or immersed port without its `Loc_Socket_<Id>` / `Loc_Immersed_<Id>` locator or such a locator without its declaration, unbound declared parameters, invalid `Choice`-value counts/ranges, default tuples matching excluded combinations, `NaN`/out-of-range scalars, or undefined enum values.
3. **Start-Up Runtime Load (`PartRegistry.Load()`):** The host reads only `elements/elements.bundle.json`, materializes plain immutable `PartDefinition` and `ConnectionMaterialDefinition` records, and binds `res://elements/<Name>/...` scenes and SVG icons. Missing or invalid bundles halt start-up with a typed error (no hardcoded fallback table or second loader). Package icons are exported as raw SVG files (`importer="keep"`), and publishing checks that the exported pack holds every scene and icon its catalogue names.
4. **Dynamic Workshop Palette:** Free Workshop and puzzle palettes enumerate `PartRegistry` placeable entries dynamically grouped by declared `ElementCategory` (`Motion`, `Goals`, `Power`, `Control`, `Structure`), excluding non-placeable material records from placement palettes while exposing them in connection selectors.
5. **Version-Free Schema:** One bundle schema (`CuriousContraptions.Bundle.BundleSchema`) exists with zero format version fields or timestamps; structural validation is the sole admission gate.

---

<a id="element-scene-contract"></a>
<a id="locator-anchored-sockets-contract"></a>
## 3. Element `.tscn` Scene & Socket Locator Contracts

Godot `.tscn` scenes inside each package are the single geometric authority for rendered art, non-rendered collision geometry, and socket transforms:

### 3.1 Strict Node Separation
| Node Role | Purpose & Rules |
| :--- | :--- |
| **`Visual` nodes** | Renderable PBR meshes conforming to [Visual & UX Design](visual-and-ux-design.md). Never queried for collision or physics sensing (`Visible` art used as a collider proxy refuses at bundle time). |
| **Collision proxy nodes (`CollisionShape3D` / `col_*`)** | Dedicated non-rendered physics proxy nodes (`CollisionShape3D` or any `col_*`-prefixed node directly under the scene root or a moving `Visual…` branch; `-col_` without prefix fails at bake). Supports `col_box`, `col_sphere`, `col_cylinder`, hollow `col_*` `MeshInstance3D` nodes carrying `metadata/wall_thickness` and `metadata/sweep_degrees`, and extruded convex polygon profiles (`ENGINE-PROFILE-COLLIDER`). `col_capsule` and arbitrary unprofiled `col_hull` proxies refuse at bundle time. |
| **Locator nodes (`Loc_Port_<Id>`, `Loc_Socket_<Id>`, `Loc_Immersed_<Id>`)** | Empty 3D nodes. A port's `Loc_Port_<Id>` is placed directly under its owning body's scene root (`Body = 0` for the scene root or `SceneBodies[Body].Root` for articulated child bodies). Each declared snap socket has one `Loc_Socket_<Id>` and each immersed port one `Loc_Immersed_<Id>`, baked relative to the scene root; a socket's local `+X` is its outward axis and `metadata/bore_radius` its bore. |
| **Articulated Sub-Trees** | Moving sub-assemblies (rotors, pistons, blades, lever arms) live under dedicated `SceneBodies[Body].Root` branches owning their own visuals, proxies, and locators. |

### 3.2 Anchor Truthfulness & `SocketWorld`
- **No Runtime Tree Search:** Build validation (`BUNDLE006`, `BUNDLE011`–`BUNDLE013`) proves every `.tscn` locator matches its package's declared body index and local coordinates. Runtime code never walks the Godot scene tree to discover sockets.
- **Dynamic World Tracking (`SocketWorld`):** Every drawn connection (solid ropes, drive belts, drive chains, hoses, ducts, or non-solid thin wires/strings/links) computes its live world-space endpoints from the owning body's committed pose and its body-frame socket anchor.
- **Zero Procedural Geometry in C#:** Procedural C# mesh generation and hardcoded coordinate/dimension tables for puzzle elements, workbench props, or wires are strictly forbidden; art lives in `.tscn` scenes and GPU-instanced connection geometry.

---

<a id="element-bundle-schema-contract"></a>
## 4. Element Bundle Schema, Bindings & Material Contracts

All bundle fields serialize bit-exactly (`f32` shortest round-trip form, vectors `[x, y, z]`, quaternions `[x, y, z, w]`, named enums rejecting numeric integers, exact `U32`/`U64` IDs, verified bit-exact round-trip per declaration and baked collider):

1. **Metadata (`ElementMetadata`):** Canonical `PartId` string key, `ElementCategory` enum, localization display key, palette order, approved RGB colour, solid/hollow/arc/decorative mesh classification (`ENGINE-ART-SOLIDITY`), `icon.svg` path, and `.tscn` scene path.
2. **Typed Parameter Schema & Exclusions:** Key (`ParameterId`), `QuantityUnit` enum, kind (`Real`, `WholeNumber`, `Boolean`, `Choice`), `f32` `[min, max, default]` (or `Choice` option names and index bounds), plus optional `ParameterRunEdit.RunControl` bound to an explicit local capability instance and `RunControlLane`.
   - **Parameter-Bound Frames, Parts & `Choice` Values (`ENGINE-PARAMETER-BOUND-FRAMES`):** `Real`, `WholeNumber`, and `Choice`-indexed `f32` value tables may drive base/child frames (`FrameA`/`FrameB`), collider dimensions/offsets, mechanical rims, socket positions, joint limits, mass/COM/inertia operands, store capacities, emitter/receiver coefficients, field magnitudes, and presentation properties (resolved at compile so table shapes remain fixed for the Run). Conditional part toggles (`WholeNumber` / `Choice` comparisons) include or omit paired visual + collider nodes together at compile; decorative-only nodes may also bind visibility directly. Delivered: a part's one list `GeometryBindings`, in which a `Real` sets one size or offset (multiplier × value + offset) of one named target: a collider of any body, a hinge's base frame, a port, a mechanical rim or a snap socket. Compile, the bench and the put-down read the same list, and admission refuses a target, component or parameter that does not exist, a component bound twice, and a binding that disagrees with the scene at the default settings. Mass operands and art have their own parameter bindings. The rest of this paragraph is not delivered.
   - **Excluded Option Tuples (`ENGINE-PARAMETER-COMBINATIONS`):** Packages may declare excluded tuples over two or more `Choice` parameters (never excluding the default tuple); edits, pastes, saves, or loads producing an excluded tuple reject atomically while authoring reads expose disabled options cleanly.
   - <a id="committed-state-binding"></a>**Committed-State Bindings:** One parameter-binding mechanism: a declared scalar value may bind to a committed scalar observation through a function from one closed set of monotonic forms, clamped inside the bound value's domain and evaluated once per tick from the previous tick's committed state, acting from the next tick without changing table counts; there is no second binding mechanism. The closed set holds three forms. (1) A declared ambient lift bound to its gas store, $A \times f$, $f$ the store's committed remaining-gas fraction clamped to $[0, 1]$, delivered first by `ENGINE-GAS-NETWORK`; it excludes a ruptured, emptied balloon still lifting its load, and the clamp keeps an overfilled store from lifting more than $A$ and an empty one from pulling down. (2) A heated envelope's lift $A(1 - T_{\text{ref}}/T)$, added to the same mechanism by `ENGINE-PARAMETER-BOUND-FRAMES`. (3) A burning body's mass $m_0 + f\,m_F$ and its uniform collider scale $\left((m_0 + f\,m_F)/(m_0 + m_F)\right)^{1/3}$, $f$ the [burn](multi-domain-simulation.md#burn)'s committed fuel fraction clamped to $[0, 1]$, $m_0$ the residue the body keeps at $f = 0$ and $m_F$ the mass the burn removes by $f = 0$ (`TH-03`: a 0.4 kg block less its 10 % ash gives $m_F$ = 0.36 kg and $m_0$ = 0.04 kg, so 0.22 kg and 0.164 m half extent at $f = 0.5$, and 0.04 kg and 0.093 m at $f = 0$), added to the same mechanism by `ENGINE-IGNITION-BLAST`; it reaches the solver through `MassDelta` and `ShapeDelta` and excludes a spent block keeping its full weight and size. Both lift forms are scaled by the one [atmosphere factor](multi-domain-simulation.md#atmosphere-factor) on their declared $A$; no form carries an atmosphere factor of its own. A later story that adopts another form adds it to this set: `ENGINE-FRACTURE` adds the falling function family of [fracture prototype question 6](constraints-drives-and-transmissions.md#fracture-prototype-questions). A bound value's floor is the lower end of its binding's declared clamp range, package data, never an engine constant.
3. **Allocation Footprint (`ElementFootprint`):** Exact body, moving body, prismatic/revolute/fixed/spherical constraint, sensor, surface, store, and network node counts per placed instance.
4. **Ports (`PortDescriptor`) & Snap Sockets:** Package-local `PortId`, domain, direction, `Body` index, optional explicit local capability/coordinate binding, local position & normal, optional `ChoicePredicate` availability, engagement class (`ENGINE-MECHANICAL-LINKS`), and `Loc_Port_<Id>`. Snap sockets (`ISnapSocketElement`) declare id, kind, capture distance and capture angle, with pose and bore from `Loc_Socket_<Id>`. Immersed ports (`IImmersedPortElement`) declare ids, with positions from `Loc_Immersed_<Id>`.
5. **Colliders (Baked From Scene):** Base and moving-body colliders baked from `.tscn` proxies (`ColliderDescriptor`): shape discriminant enum, extents / hollow SDF / extruded profile parameters, body-local pose, `TargetMask` / `TargetSelector`, optical/acoustic/radiation material coefficients, and canonical `f32` `ContactMaterialDeclaration` (`restitution`, `bounceThreshold`, `friction`, `rollingResistance`). No declaration member lists colliders directly.
6. **Mechanical Payload:** Bodies declared independently of joints, each with its motion kind (`RigidMotionKind`: `Static`, `Dynamic`), declaration-owned mass/COM/principal frame & inertia operands and per-body baked colliders; sliders/hinges/fixed/spherical joints that each name both bodies explicitly (`bodyA`, `bodyB`, either of which may be static) with both local frames and initial coordinates, never an implicit base body; coordinate/carrier/region `DrivenSurface` lists, tensile sheave radii/winding axes, sparse list-valued `CompliantSurface`s, `PlanarGuide`s, `ContactWork` / `IntegrityObserver` lists, and declared `TargetMask` participation; `FractureLimit` records (target: a joint, attachment or rope tie, or a body's collider, declared collider set or all its colliders; measure enum; literal limit or committed-state binding; hold in windows; axis in body A's joint frame for an axial, shear or bending measure) and fragment companion records (the limit whose break activates them, pose in the parent's frame, mass frame, colliders), a partial break also declaring the remaining body's post-break mass frame ([Constraints §5](constraints-drives-and-transmissions.md#load-fracture), `ENGINE-FRACTURE`).
7. **Electrical & Resource Payloads:** Independently identified sources, finite stores, switches, N-input boolean logic nodes, and consumers with internal supply edges.
8. **Signal Payload:** Capability-named local `SignalNodeId` declarations (`PulseCount`, `Memory`, `Level`, `Threshold`, `Edge`, `Timer`), internal edges, and exact public-port bindings.
9. **Events & Presentation Bindings:** Capability-named `SimulationEventKind` declarations plus independent `PresentationBinding` entries (`BindingDescriptorId` kinds `1–9`, `FeedbackKind` `1–12`, `PresentationProperty`, `PresentationValueMapping`, `PresentationCurve`, `PresentationOverlap`, sole property writer).
10. **Connection Materials (`ENGINE-CONNECTION-MATERIALS`):** Non-placeable bundle entries keyed by typed ID + domain declaring solid/thin strand physics and art (`Rope`, `Drive belt`, `Drive chain`, `Hose`, `Duct`, vs non-solid `ThinString`, `ThinWire`, `Mechanical link` rigid twin-strand): span stiffness/damping, strand diameter & collider segment rule (straight static runs validate obstruction at edit and compile), cutting resistance, mechanical ratio law (coordinate vs pitch-radius $\omega_{\text{in}} r_{\text{in}}/r_{\text{out}}$), slip capacity, engagement class, and line volume/throat.

Admission rejects missing/duplicate required fields, unknown fields, non-finite values, undefined enums, body/collider count mismatches, and dangling local references atomically.

---

## 5. Ten Declarative Record Families

Every package compiles cleanly into these ten engine-level capability families without per-element branching:

| Record Family | Declared Data | Compiled Runtime Owner |
| :--- | :--- | :--- |
| **1. Assembly & Instance** | Bundle `PartId`, stable `U32` member keys, `CellOrigin`/`LocalPosition`/`CanonicalRotation`, validated parameter map (`RunControl` / `Choice` tuples), inventory, difficulty profile | Main-thread Logical Machine Graph (`WorkshopGenericInstance` / `MachinePart`) |
| **2. Body, Collider & Material** | `Static`/`Dynamic` motion kind, mass/COM/principal frame/inertia, pose, analytic/hollow SDF/profile shapes, `ContactMaterialDeclaration`, `TargetMask` | Shared-memory 64-byte SoA tables + Dual Quad-BVH & 4-lane Narrowphase (`ENGINE-SOA-SIMD`) |
| **3. Constraint, Drive & Surface** | `Prismatic` / `Revolute` / `Fixed` / `Spherical`, `MechanicalTransmission` & `ConnectionMaterial` links, `TensileSpan`, `DrivenSurface`, sparse `CompliantSurface`, `AssemblyJoint`, `FractureLimit` | One `Row` table and island kernel ([Physics Core §5.5](physics-core-and-soa.md#row-table)) |
| **4. Force Region & Field** | Unbounded gravity + box/cylinder/cone `FieldForce`, `PlanarGuide`, `Airflow`, `Buoyancy`, `TargetMask` | Substep force accumulation & spatial BVH queries |
| **5. Resource Store & Domain Port** | Electrical/enthalpy/species/gas/liquid/granular/fuel finite stores, optical/acoustic/thermal/radiation/treatment properties | Domain solvers staged in the [Physics Core §4 tick order](physics-core-and-soa.md#solver-model) & conservative settlement |
| **6. Sensor & Contact Observation** | Indexed arbitrary-pair contacts (`Residence`, `AperturePassage`, `ContactLoad`, `OrientationTilt`, `ContactTrigger`, `IntegrityObserver`, `CoordinateTravel`, begin/end touch, domain gauges), `TargetMask` | Substep-endpoint / tick evaluators → `WorkshopRead` & SPMC `EventRing` |
| **7. Controller Definition** | Finite states, N-input boolean/enum/event/threshold/edge nodes, integer tick timers (one-shot & rearming/zero-duration), saturating counts, Reset-dominant latch | C# tick-boundary discrete DAG (`WorkshopActivationCompiler`) |
| **8. Goal Definition** | All-of list of quantity, rate-window, ordered-event (`ActivatedAfter`/`SuppliedAfter`), travel, count, hold, and protected-end-state predicates | `WorkshopGoalEvaluator` over committed reads & occurrences |
| **9. Animation Definition** | Evaluator kind (`Clip`, `ExponentialFollow`, `Impulses`, `Oscillation`, `Wavefront`), curve/overlap parameters, clock projection, source handle | 60 Hz `AnimationWorker` (`BindingDescriptorId` `1–9` / `AnimationBatch`) |
| **10. Presentation Binding** | Sealed `BindingDescriptorId`, target property (`UniformScale` → axis, colours, transforms), sole writer guarantee, typed value/state map (`Identity`, `SineCyclesToUnit`, `StateValues`, `Wrap`, `ClampToEndpoints`) | `AnimationWorker` batched output + GPU instanced draw batches (`ENGINE-INSTANCED-RENDERING`) |

---

<a id="multi-domain-port-contract"></a>
<a id="forward-conversion-zero-backwards-compatibility"></a>
## 6. Multi-Domain Port Compatibility Contract

Connections in the Logical Machine Graph obey **one uniform validation rule**:
1. **Domain Equality:** $\text{Domain}(P_{\text{source}}) == \text{Domain}(P_{\text{target}})$. Admitted closed `SimulationDomain` values cover `Activation`, `Electrical`, `Rope`, `Mechanical`, `Fluid`, `Audio`, `Optical`, `Thermal`, and `Radiative`.
2. **Directional & Material Pairing:** Exactly one `Output` port pairs with one `Input` port, or two compatible `Bidirectional` / `mount`-to-`point` ports (`ENGINE-ASSEMBLY-JOINTS`). Declared `ChoicePredicate` availability and required `ConnectionMaterial` domain/engagement class must agree on both endpoints; straight static strands reject overlapping non-endpoint colliders.
3. **Domain Topology & Compilation:**
   - **`Electrical`:** Multi-drop branching permitted; compiles into `CompiledSupplyGraph` (reachability + N-input boolean gates + finite `dt`-scaled store allocation).
   - **`Activation`:** Fan-in permitted on `Pulse` inputs; `Level` inputs admit one active driver; monotone self-edges and positive-interval oscillator loops admit while nonmonotone cycles (`NonmonotoneFeedback`) reject atomically (`ENGINE-SIGNAL-NODES`).
   - **`Mechanical` / `Rope`:** Bilateral/slip/toothed ratio, assembly joint, or tensile connections compile into rows of the one `Row` table plus optional solid `ConnectionMaterial` strand colliders.
   - **`Fluid`, `Optical`, `Audio`, `Thermal`, `Radiative`:** Compile strictly from typed domain ports into their single shared domain solver table.

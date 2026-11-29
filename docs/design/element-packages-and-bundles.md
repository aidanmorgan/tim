# Element Packages, `.tscn` Scenes & Compile-Time Bundle

This document defines the **single mechanism by which puzzle elements enter the game engine**: isolated declaration packages (`elements/<Name>/`), Godot `.tscn` scenes with explicit collision proxies and `Loc_Port_<Id>` socket locators, build-time bundle generation (`tools/BundleElements`), start-up loading (`PartRegistry`), and multi-domain port compatibility.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Isolated package anatomy and zero-element-assumption guarantees.
> - **Level 2 (§2):** Build-time element bundle compilation & start-up loading (`PartRegistry`).
> - **Level 3 (§3–§4):** Godot `.tscn` scene & `Loc_Port_<Id>` / `SocketWorld` contracts, plus version-free bundle JSON schema.
> - **Level 4 (§5–§6):** Ten declarative record families and strict multi-domain port compatibility rules.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Scene Graph & Compilation](scene-graph-and-compilation.md), [Visual & UX Design](visual-and-ux-design.md).

---

<a id="zero-element-assumptions"></a>
<a id="zero-element-assumptions-contract"></a>
<a id="general-data-driven-engines"></a>
## 1. Isolated Element Package Principles

Every puzzle element (`CAT-001`–`072`, `EL-001`–`216`, `TH-01`–`37`, `RAD-01`–`22`, `GAP-01`–`09`) is **pure declaration data** inside its own `elements/<Name>/` directory:
1. **Contract-Only Dependencies:** References only `CuriousContraptions.Abstractions` and the domain Abstractions it requires (`Mechanical`, `Electrical`, `Fluid`, `Signal`), never engine internals (`CuriousContraptions.Core`, `engine/`) or sibling packages.
2. **Extensible Identity:** Elements are keyed at runtime strictly by bundle-issued strongly typed `PartId` records—never closed enums (`WorkshopPartKind` is prohibited) or hardcoded element constants.
3. **Package-Local Typed Ports:** Port identities are package-local and strongly typed, decoupled from closed `Domain`, `Direction`, and role enums so an element may declare multiple independent ports of the same role bound explicitly to local capabilities/coordinates.
4. **Declarative-Only Payloads:** Package definitions contain immutable scalar/vector values, local indices, and `TargetSelector` masks—never delegates, callbacks, expression strings, or per-element tick hooks.

---

<a id="element-packages-and-bundle"></a>
<a id="element-bundle-loading-contract"></a>
## 2. Element Bundle Compilation & Loading (`tools/BundleElements` → `PartRegistry`)

There is **one** catalogue authority from build time through runtime UI discovery:

1. **Build-Time Discovery (`tools/BundleElements`):** An MSBuild build step globs `elements/*/*.csproj`, inspects every `IPuzzleElementDeclaration`, extracts `.tscn` collision proxies and validates `Loc_Port_*` socket locators (`SceneGeometryExtractor.cs` / `BundleValidator.cs`), and emits one validated bundle (`elements/elements.bundle.json`).
2. **Build-Time Failure Semantics:** The build fails immediately—naming the offending package and field—on duplicate canonical IDs, missing `.tscn` proxy nodes, body/collider mismatches, unanchored ports, `NaN`/out-of-range scalars, or undefined enum values.
3. **Start-Up Runtime Load (`PartRegistry.Load()`):** The host reads only `elements/elements.bundle.json`, materializes plain immutable `PartDefinition` records, and binds `res://elements/<Name>/...` scenes and SVG icons. Missing or invalid bundles halt start-up with a typed error (no hardcoded fallback table or second loader).
4. **Dynamic Workshop Palette:** Free Workshop and puzzle palettes enumerate `PartRegistry` entries dynamically grouped by declared category (`Motion`, `Goals`, `Power`, `Control`, `Structure`).
5. **Version-Free Schema:** One bundle schema exists with zero format version fields or timestamps; structural validation is the sole admission gate.

---

<a id="element-scene-contract"></a>
<a id="locator-anchored-sockets-contract"></a>
## 3. Element `.tscn` Scene & Socket Locator Contracts

Godot `.tscn` scenes inside each package are the single geometric authority for rendered art, non-rendered collision geometry, and socket transforms:

### 3.1 Strict Node Separation
| Node Role | Purpose & Rules |
| :--- | :--- |
| **`Visual` nodes** | Renderable PBR meshes conforming to [Visual & UX Design](visual-and-ux-design.md). Never queried for collision or physics sensing. |
| **Collision proxy nodes (`CollisionShape3D` / `col_*`)** | Dedicated non-rendered physics proxy nodes (`CollisionShape3D` or any `col_*`-prefixed node directly under the scene root or a moving `Visual…` branch; `-col_` without prefix fails at bake; no `Collision/` wrapper group). Supports `col_box`, `col_sphere`, `col_cylinder`, and hidden hollow `col_*` `MeshInstance3D` nodes carrying `metadata/wall_thickness` and `metadata/sweep_degrees`. `col_capsule` and `col_hull` are refused at bundle time (`SceneGeometryExtractor.cs`), with convex extruded profiles as the `ENGINE-PROFILE-COLLIDER` target. |
| **Locator nodes (`Loc_Port_<Id>`)** | Empty 3D locator nodes named `Loc_Port_<Id>` (and `Loc_Port_mouth_start` / `Loc_Port_mouth_end` for tube mouths), placed directly under their owning body's scene root (`Body = 0` for the scene root or `SceneBodies[Body].Root` for articulated child bodies; `PackageValidator.cs`; no `Locators/` wrapper group). |
| **Articulated Sub-Trees** | Moving sub-assemblies (rotors, pistons, blades, lever arms) live under dedicated `SceneBodies[Body].Root` branches owning their own visuals, proxies, and locators. |

### 3.2 Anchor Truthfulness & `SocketWorld`
- **No Runtime Tree Search:** Build validation (`BUNDLE006`, `BUNDLE011`–`BUNDLE013`) proves every `.tscn` locator matches its package's declared body index and local coordinates. Runtime code never walks the Godot scene tree to discover sockets.
- **Dynamic World Tracking (`SocketWorld`):** Every drawn connection (tensile ropes, drive belts/chains, electrical cables, signal wires, fluid hoses) computes its live world-space endpoints from the owning body's committed `WorkshopPoseRing` / `WorkshopRead` pose and its body-frame socket anchor.
- **Zero Code-Defined Meshes:** Procedural C# mesh generation (`ui/WorkshopArtwork.cs`) and hardcoded dimension tables are strictly prohibited outside legacy cleanup (`LEGACY-PARTART-PURGE`).

---

<a id="element-bundle-schema-contract"></a>
## 4. Element Bundle Schema Contract

All bundle fields serialize bit-exactly (`f32` shortest round-trip form, vectors `[x, y, z]`, quaternions `[x, y, z, w]`, named enums rejecting numeric integers, exact `U32`/`U64` IDs, verified bit-exact round-trip per declaration and baked collider):

1. **Metadata:** Canonical string key, category enum (`Motion`, `Goals`, `Power`, `Control`, `Structure`), localization display key, `icon.svg` path, and `.tscn` scene path.
2. **Typed Parameter Schema:** Key, `QuantityUnit` enum, kind (`Real`, `WholeNumber`, `Boolean`, `Choice`), `f32` `[min, max, default]` (or `Choice` option names and index bounds), plus optional `ParameterRunEdit.RunControl` bound to an explicit local capability instance and `RunControlLane`.
3. **Allocation Footprint:** Exact body, moving body, prismatic constraint, revolute constraint, and network node counts per placed instance.
4. **Ports:** Strongly typed package-local port ID (separate from `Domain`, `Direction`, and role enums), owning `Body` index, optional explicit local capability/coordinate binding, body-frame local position & outward normal, and expected `Loc_Port_<Id>` name.
5. **Colliders (Baked From Scene):** Base body's colliders baked from the package scene's collider proxies (declarations state none): shape discriminant enum, extents / hollow SDF parameters, body-local pose, `TargetSelector` mask, and canonical `f32` material (`restitution`, `bounceThreshold`, `staticFriction`, `dynamicFriction`, `rollingResistance`).
6. **Mechanical Payload:** Kinematic mode (`Static`, `Dynamic`), declaration-owned mass/COM/principal frame & 3×3 inertia evaluation over package parameters, sliders/hinges with base & moving local frames and initial coordinates plus one baked collider list per moving body in package body order (sliders, then hinges), explicit coordinate/carrier/region `DrivenSurface`, tensile sheave radii/winding axes, `CompliantSurface`, `PlanarGuide`, `ContactWork`, and `TargetSelector` policies (`AllDynamic`, `AllPayloads`, `Named`).
7. **Electrical & Resource Payloads:** Independently identified sources, finite stores, switches, gates, and consumers with internal supply edges.
8. **Signal Payload:** Typed local `SignalNodeId` declarations, internal edges, and exact public-port bindings for sensing, latches, counters, timers, memory, and oscillators.
9. **Events & Presentation Bindings:** Capability-named `SimulationEventKind` declarations plus independent presentation bindings (`DescriptorKind`, `TargetKind`, `FeedbackKind`, unit/range scale map, curve/overlap policy, sole property writer).

Admission rejects missing/duplicate required fields, unknown fields, non-finite values, undefined enums, body/collider count mismatches, and dangling local references atomically.

---

## 5. Ten Declarative Record Families

Every package compiles cleanly into these ten engine-level capability families without per-element branching:

| Record Family | Declared Data | Compiled Runtime Owner |
| :--- | :--- | :--- |
| **1. Assembly & Instance** | Bundle `PartId`, stable `U32` member keys, grid/local transforms, validated parameter map (`RunControl` optional), inventory, difficulty mode | Main-thread Logical Machine Graph (`MachinePart`) |
| **2. Body, Collider & Material** | Kinematic mode, mass/COM/principal frame/inertia, pose, analytic/hollow SDF shapes, material coefficients, `TargetSelector` | Compiled ABI + Dual Quad-BVH & Narrowphase |
| **3. Constraint, Drive & Surface** | `Prismatic` (8 rows + bounded servo), `Revolute` (10 rows + stop/friction/torque drive), `MechanicalTransmission`, `TensileSpan`, `DrivenSurface`, `CompliantSurface` | Shared WASM SIMD TGS Soft Solver |
| **4. Force Region** | Spatial bounds (box, cylinder, cone), bounded field law (gravity, `PlanarGuide`, airflow, buoyancy), `TargetSelector` | Worker substep force accumulation |
| **5. Resource Store & Domain Port** | Electrical/enthalpy/species/gas finite stores, optical/acoustic/thermal/fluid/radiation node properties | Domain conservation solvers & Phase 4 settlement |
| **6. Sensor & Contact Trigger** | Observable kind (`Residence`, `AperturePassage`, `ContactLoad`, `OrientationTilt`, `ContactTrigger`, gauge), `TargetSelector`, dwell/thresholds | Substep-endpoint evaluator → `WorkshopRead` / `EventRing` |
| **7. Controller Definition** | Finite states, boolean/enum/event tests, integer tick timers/counters, Reset-dominant priority | C# tick-boundary discrete controllers |
| **8. Goal Definition** | Quantity, rate-window, ordered-event, and protected-end-state predicates | C# Goal Evaluator over committed reads & occurrences |
| **9. Animation Definition** | Evaluator kind (`Clip`, `Follow`, `Impulse`, `Oscillation`, `Occurrence`), curve parameters, clock projection, source handle, overlap rule | 60 Hz Animation Worker (`AnimationBatch`) |
| **10. Presentation Binding** | Target property (`AnimationProperty`), sole writer guarantee, descriptor baseline (`BindingDescriptorId`), typed value/state map | Main-thread renderer & GPU instanced batches (`ENGINE-INSTANCED-RENDERING`) |

---

<a id="multi-domain-port-contract"></a>
<a id="forward-conversion-zero-backwards-compatibility"></a>
## 6. Multi-Domain Port Compatibility Contract

Connections in the Logical Machine Graph obey **one uniform validation rule**:
1. **Domain Equality:** $\text{Domain}(P_{\text{source}}) == \text{Domain}(P_{\text{target}})$. Admitted closed domains (`WorkshopConnections.cs`, `SimulationDomain`): `Activation`, `Electrical`, `Rope`, `Mechanical`, `Optical`, `Fluid` (and target `Acoustic`, `Thermal`, `Radiative`).
2. **Directional Pairing:** Exactly one Exposed (`Output`) port pairs with one Accepted (`Input`) port (or bidirectional conserved vessel pairs sharing declared manifold port semantics).
3. **Domain Topology & Compilation:**
   - **`Electrical`:** Multi-drop branching permitted; compiles into `CompiledSupplyGraph` (reachability + MNA + finite store allocation).
   - **`Activation`:** Fan-out permitted on pulse inputs (one resolved source on level inputs); unbuffered instantaneous cycles without a positive-duration timer reject atomically during `WorkshopActivationCompiler`.
   - **`Mechanical` / `Rope`:** Bilateral joint/ratio/tensile pairs compile into `Prismatic`/`Revolute`/`MechanicalTransmission`/`TensileSpan` TGS rows.
   - **`Fluid`, `Optical`, `Acoustic`, `Thermal`, `Radiative`:** Compile strictly from typed domain ports into their respective single shared multi-domain solver table.

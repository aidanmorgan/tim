# Hollow SDF Geometry (`Tube`, `Frustum`, `Torus`)

Hollow passages (pipes, funnels, bends, sensor collars) and dynamic/static rings use **one shared revolved-meridian analytic SDF mechanism** inside the WASM SIMD128 `f32` solver ([Capability Inventory](physics-core-and-soa.md#capability-inventory)) on **both static and dynamic bodies** (since `engine-multi-collider-dynamic`, published `28a2d302`), replacing concave triangle meshes completely.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Three analytic profile shapes (`Tube`, `Frustum`, `Torus`), binary ABI lanes, `.tscn` proxy extraction, and admission bounds.
> - **Level 2 (§2):** Canonical hollow compositions across static & dynamic element parts.
> - **Level 3 (§3–§4):** Exact pair contact evaluation, `RemoveInternalHollowEdges` seam continuity, and the `5 mm` art-vs-collider error bound.

---

<a id="declaration-data"></a>
## 1. Revolved Profile Kinds & Declaration Data

Each shape revolves a 2D meridian around its local `+Y` axis (`HollowSolid` in `engine/gpu/HollowGeometry.cs`):
- **`Tube` (annular cylinder):** $\rho \in [r_i, r_o],\; y \in [-h, h]$ over $2\pi$, with flat annular end faces.
- **`Frustum` (tapered wall):** quadrilateral $(r_0 - t, -h), (r_0, -h), (r_1, h), (r_1 - t, h)$ over $2\pi$ with constant radial wall $t$.
- **`Torus` (ring or arc):** annulus $r_i \le |(\rho - R, y)| \le r_o$ ($r_i = 0$ for solid tube cross-section) swept over $a \in [0, \theta]$ from `+X` toward `+Z` ($\theta \in (0, \pi]$ or $2\pi$) with flat annular end faces.

### Binary Lanes, `.tscn` Proxies & Admission
- **Shared ABI Lanes (`ColliderDescriptor.Radius` & `HalfExtents`):**
  - `Tube`: `radius` $= r_o$, `halfExtents` $= (r_i, h, 0)$.
  - `Frustum`: `radius` $= r_0$ (outer at $-h$), `halfExtents` $= (t, h, r_1)$.
  - `Torus`: `radius` $= R$, `halfExtents` $= (r_i, r_o, \theta)$.
- **`.tscn` Proxy Extraction (`tools/BundleElements/SceneGeometryExtractor.cs`):** Hidden `col_*` `MeshInstance3D` nodes sharing the part's mesh resource at uniform scale:
  - `CylinderMesh` (caps off) + `metadata/wall_thickness` $t$ $\to$ `Tube` (equal radii) or `Frustum` (unequal radii).
  - `TorusMesh` $\to$ full solid `Torus` (with `metadata/sweep_degrees` and `metadata/wall_thickness` for partial arcs or hollow tubes).
- **Admission (`ColliderDeclaration.Validate`):** Refuses tubes/frustums with bore $< 1/64\text{ m}$ or wall $< 1/1024\text{ m}$, equal-radii frustums, self-intersecting tori ($R \le r_o$), invalid sweeps, or non-finite values. Dynamic parts take their own support displacement (`WorkshopConstraintSolver.cs:161`) and combine hollow colliders cleanly with declaration-owned mass/COM/inertia.
- **Scratch & Placement Guard:** `HollowContactQuery` holds bounded feature candidates (`152` box, `75` cylinder, `17` sphere; sphere covers one closest surface plus four points per segment-end rim). Intersecting independent dynamic payloads refuse atomically (`InvalidConstruction`, `0.1 mm` slop); constrained mechanism children retain their declared own-parent contacts.

---

## 2. Canonical Hollow Configurations

| Part | Declared Hollow Colliders |
| :--- | :--- |
| **Clear pipe** | Shell `Tube` (`r_i=0.65`, `r_o=0.7`, `h=length/2+0.09`) + two collar `Torus` rings (`R=0.715`, `r_o=0.065`) |
| **45° / 90° bends** | `Torus` arc (`R=2.4`, bore `0.65`, wall `0.7`, `45°`/`90°`) + `9 cm` `Tube` stubs + two collar tori |
| **Funnel** | `Frustum` (`r₀=1.35`, `r₁=0.7`, `t=0.05`) + `9 cm` `Tube` stubs + inlet (`R=1.365`) & outlet (`R=0.715`) collars |
| **Aperture / Gate sleeves** | Bore `Tube` (`0.65–0.82`) or sleeve (`0.65–0.7`) + end collars (`0.65–0.78`) |
| **Dynamic & moving rings/seams** | Bumper top ring (`0.49`, `0.018`), Basketball seam, Weight bands & lifting eye, Pressure plate ring, and Linear pusher slider head ring (`0.245`, `0.01`) collide as drawn through `Torus`/`Tube` + declared mass/COM/inertia |

---

<a id="pair-rules"></a>
## 3. Pair Evaluation & Seamless Joints (`RemoveInternalHollowEdges`)

- **Sphere:** Evaluates exact closest point on `HollowSolid.Distance` plus, for full revolutions within speculative margin, nearest points in three quarter-turn meridians so centred balls rest stably around full bores/rims; partial tori include four points per end rim.
- **Box, Cylinder, Plane & Hollow Partners:** Plane or another hollow collider pairs with a hollow collider whenever **at least one body moves** (two static bodies never pair) through the same `HollowContactQuery`. Feature candidates merge within `1 mm` and reduce to 4 area-maximizing extreme points per normal block.
- **Internal Seam Pruning (`WorkshopCollisionKernels.RemoveInternalHollowEdges`):** Drops any contact whose surface point lies on or inside another hollow collider touched by the same body within `1 mm` at a strictly smaller gap, preventing snags across snapped tubes, bends, and collars while preserving outer free lips.

---

<a id="surface-error-bound"></a>
## 4. Surface-Error Bound & Verification

- **Analytic Precision:** Near-origin `HollowSolid` distance accuracy $\le 10^{-5}\text{ m}$ (+ `0.5 mm` resting slop); impacts honor `5%` temporary penetration and energy bounds ([Numerical Envelope](physics-core-and-soa.md#game-grade-envelope)).
- **Mesh vs Analytic Bound ($\le 5\text{ mm}$):** Circular meshes limit chord error $r(1 - \cos(\pi/n))$ (`64` major × `16` tube segments hold `1.43 m` funnel collars $\le 2.98\text{ mm}$, `0.7 m` shells `0.844 mm`, and `R = 2.4 m` bends `4.368 mm`).
- **Required Controls:** Oversize cargo jams at inlet; side-aimed cargo misses cleanly; initial interpenetration rejects atomically; exact Reset and Save/Load preserve canonical state.

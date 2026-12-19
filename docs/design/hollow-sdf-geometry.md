# Hollow SDF Geometry (`Tube`, `Frustum`, `Torus`)

Hollow passages (pipes, funnels, bends, sensor collars) and dynamic/static rings use **one shared revolved-meridian analytic SDF mechanism** inside the WASM SIMD128 `f32` solver ([Capability Inventory](physics-core-and-soa.md#capability-inventory)) on **both static and dynamic bodies**, executing through unified distance/gradient queries rather than triangle meshes.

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
- **Admission (`ColliderDeclaration.Validate`):** Applies the [Thinnest Admitted Solid](physics-core-and-soa.md#thinnest-admitted-solid) rule (wall $t$, $r_o - r_i$ of a tube and of a hollow torus $\ge 1/256\text{ m}$; half-height $h$ and a solid torus's $r_o \ge 1/512\text{ m}$; partial sweep $\theta \ge \theta_{\min}$ with inner arc $(R - r_o)\,\theta \ge 1/256\text{ m}$) and refuses tubes/frustums with bore $< 1/64\text{ m}$, equal-radii frustums, self-intersecting tori ($R \le r_o$), invalid sweeps, or non-finite values. Dynamic parts take their own support displacement (`WorkshopConstraintSolver.cs`) and combine hollow colliders cleanly with declaration-owned mass/COM/inertia.
- **Scratch & Placement Guard:** `HollowContactQuery` holds bounded feature candidates (`152` box, `75` cylinder, `17` sphere; sphere covers one closest surface plus four points per segment-end rim). Intersecting independent dynamic payloads refuse atomically (`0.1 mm` slop) as the edit refusal `WorkshopEditRejection.InitialOverlap`, whose cause is the typed `AdmissionRefusal.InitialInterpenetration`; the refusal comes from the compile-side admission defined in [Scene Graph & Compilation §1, Building Edits & Initial Overlap Rejection](scene-graph-and-compilation.md#1-main-thread-logical-machine-graph). Constrained mechanism children retain their declared own-parent contacts: a child's own parent is the body its declared joint attaches it to within its own part.

---

## 2. Canonical Hollow Configurations

| Part Family | Declared Hollow Colliders |
| :--- | :--- |
| **Straight pipe** | Shell `Tube` (`r_i=0.65`, `r_o=0.7`, `h=length/2+0.09`) + two collar `Torus` rings (`R=0.715`, `r_o=0.065`) |
| **Curved bends** | `Torus` arc (`R=2.4`, bore `0.65`, wall `0.7`, `45°`/`90°`) + `9 cm` `Tube` stubs + two collar tori |
| **Tapered funnel** | `Frustum` (`r₀=1.35`, `r₁=0.7`, `t=0.05`) + `9 cm` `Tube` stubs + inlet (`R=1.365`) & outlet (`R=0.715`) collars |
| **Aperture / Gate sleeves** | Bore `Tube` (`0.65–0.82`) or sleeve (`0.65–0.7`) + end collars (`0.65–0.78`) |
| **Dynamic rings/bands** | Exposed structural bands, lifting eyes, and bumper/head rings collide identically to their drawn silhouettes through `Torus`/`Tube` + declared mass/COM/inertia. The criterion for a ball: a surface marking, its seam or stripe included, is printed flush (within `0.5 mm` of the surface) with no collider (the Basketball, owner ruling of 16 December 2026; the Tennis ball, owner decision 24i); a raised band that the owner or the element spec declares physical keeps its `Torus` collider, as the Baseball's band does by the owner's choice of 21–22 November 2026 |

---

<a id="pair-rules"></a>
## 3. Pair Evaluation & Seamless Joints (`RemoveInternalHollowEdges`)

- **Sphere:** Evaluates exact closest point on `HollowSolid.Distance` plus, for full revolutions within speculative margin, nearest points in three quarter-turn meridians so centred balls rest stably around full bores/rims; partial tori include four points per end rim.
- **Box, Cylinder, Plane & Hollow Partners:** Plane or another hollow collider pairs with a hollow collider whenever **at least one body moves** (two static bodies never pair) through the same `HollowContactQuery`. A plane takes the hollow solid's support toward it near five references (the plane's origin and the solid's reach along its ±X and ±Z) and its support in each of 16 meridians spaced evenly from the deepest support's azimuth, so a solid lying within the speculative margin over more than one region (a ring lying nearly flat, a tube standing nearly on its end) keeps a point in each region it reaches and its contact follows the lowest region as it moves. Feature candidates merge within `1 mm`. Against a plane, box or cylinder they reduce to 4 area-maximizing extreme points per manifold ([Physics Core §5.2](physics-core-and-soa.md#52-4-lane-narrowphase-hollow-sdfs--speculative-ccd) item 3). A sphere's manifold with a hollow collider is not reduced, as before initial-overlap-refusal. Two hollow colliders keep every merged candidate (coordinator ruling 49, initial-overlap-refusal): between two thin hollow colliders, the reduction with the far-face rule below let four thin-wall drops (a tilted tube onto a static, a floating and a standing tube, and the sideways drop) cross at ticks 4 to 10, and keeping every candidate holds them (measured). Plane, box and cylinder partners keep the reduction, and no measured scene has shown it drop a loaded region. A solid box or cylinder lying across a `1/256 m`-walled tube's bore, 0.1 mm inside both opposite inner walls and driven at 4.4 m/s into one, stayed within 0.6 mm of the bore (`ThinWallHollowContactTests`). That shows the inner-wall narrowphase holds a solid against a thin bore wall; it does not test the reduction, which keeps the deepest point and then the farthest, one in each end region. Unproven: a solid partner pressed into two opposed regions of a `1/256 m` hollow collider at once, with both regions loaded. That scene and pairs beyond these are `ENGINE-TUNNEL-QUALIFICATION`'s.
- **Hollow–Hollow Surface Witnesses:** Each face of either solid is sampled against the other's `HollowSolid.Distance` on a 33 × 33 grid. Every grid minimum is refined by coordinate descent within its one-cell bracket in both coordinate orders (two passes each), and the deeper result is kept: a deep minimum lies on the other solid's medial crease, where one order can stop short. One search serves two readings. **Depth:** every witness's gap is how deep that surface lies inside the other solid, whatever its normal; admission and the placement composer take the smallest gap over every witness and every contact candidate as the pair's interpenetration ([Scene Graph & Compilation §1](scene-graph-and-compilation.md#1-main-thread-logical-machine-graph)). **Contact normal:** a witness's normal is the direction in the target's incident cone at the witness best aligned with the source's reversed incident cone there, with ties going to the nearest feature's normal. The incident cone is spanned by the normals of the features within the `0.2 mm` contact allowance of the nearest, so it has both faces at a crease. The runtime receives the witness as a contact, at every depth, only when that best alignment is positive: co-oriented surfaces, such as coplanar ends side by side or identical walls inside each other, oppose nothing and push nowhere, though their depth still refuses an authored start. Witnesses and supporting pairs merge by point alone, within the `1 mm` above, the deeper kept. A supporting pair takes a feature of the target only when it lies within the `0.2 mm` contact allowance of the target's own distance at the witness: a deeper feature is the solid's far face, across its wall from the witness's nearest surface, and no push-out direction. Both faces of one thin wall otherwise gave a witness two nearly antiparallel rows (normals 179.8° apart in a thin tube dropped coaxially onto another), whose Push face drove the witness through the wall.
- **Hollow–Hollow Limits (owned by `ENGINE-TUNNEL-QUALIFICATION`):** Two thin tubes meeting end on have no contact once one end lies more than half a wall inside the other's (none at 2.5 to 3.5 mm for a `1/256 m` wall, measured in initial-overlap-refusal); an end-on landing comes to rest within half a wall of touching ([Physics Core §7](physics-core-and-soa.md#game-grade-envelope) Temporary Penetration, the envelope `ThinWallHollowContactTests` asserts; 0.2 mm measured), up to a 50 m/s closing speed, the most one energy source plus a fall through the bench volume gives. Two identical hollow colliders on one pose read no depth through their own pair, so admission does not refuse that start through it. No Run starts from it while every `Dynamic` body that declares a Tube, Frustum or Torus collider also declares a solid collider that encloses part of it deeper than the `0.1 mm` placement tolerance: two such bodies with identical hollow colliders on one pose put each one's hollow collider that deep inside the other's solid, a pair that reads the depth and refuses the start. `CatalogueIntegrationTests.GuardEveryMovingHollowColliderIsEnclosedByASolidColliderOfItsBody` enforces the precondition on the committed bundle at every corner of each body's collider-binding parameter ranges, by admission's own overlap measure; initial-overlap-refusal's run log (E18) records two weights whose hook rings coincide refused through each ring and the other weight's cylinder, and admitted once the rings are removed. Two static colliders never pair.
- **Internal Seam Pruning (`WorkshopCollisionKernels.RemoveInternalHollowEdges`):** Drops any contact whose surface point lies on or inside another hollow collider touched by the same body within `1 mm` at a strictly smaller gap, preventing snags across snapped tubes, bends, and collars while preserving outer free lips.

---

<a id="surface-error-bound"></a>
## 4. Surface-Error Bound & Verification

- **Analytic Precision:** Near-origin `HollowSolid` distance accuracy $\le 10^{-5}\text{ m}$; resting and temporary penetration and energy follow the [Numerical Envelope](physics-core-and-soa.md#game-grade-envelope), whose resting bound keeps a body short of the mid-plane of the thinnest admitted solid.
- **Mesh vs Analytic Bound ($\le 5\text{ mm}$):** Circular meshes limit chord error $r(1 - \cos(\pi/n))$ (`64` major × `16` tube segments hold `1.43 m` funnel collars $\le 2.98\text{ mm}$, `0.7 m` shells `0.844 mm`, and `R = 2.4 m` bends `4.368 mm`).
- **Required Controls:** Oversize cargo jams at inlet; side-aimed cargo misses cleanly; initial interpenetration rejects atomically; exact Reset and Save/Load preserve canonical state.

# High-Performance WASM SIMD Physics Core & Memory Layout

This document defines the **parallel, data-oriented WASM Threads + SIMD128 IEEE-754 `f32` physics engine** for Curious Contraptions. It simulates hundreds of concurrent multi-domain bodies with zero steady-state allocations at fixed **480 Hz** substeps ($h = 1/480\text{ s}$; `8`, **4**, or `2` substeps per `60` / **120** default / `240 Hz` committed tick).

> **Progressive Disclosure Guide:**
> - **Level 1 (§1–§2):** WASM Threads + SIMD128 concurrency, Tri-Graph boundaries, columnar SoA/SIMD design, and single-mechanism invariants.
> - **Level 2 (§3):** Canonical `f32` precision, 64-byte-aligned columnar SoA shared-memory tables (`ENGINE-SOA-SIMD`), batched spatial queries (`ENGINE-SPATIAL-QUERIES`), and schema-generated ring/wire boundaries (`ENGINE-WIRE-ABI`).
> - **Level 3 (§4–§5):** Unified staged tick pipeline (`[EL-176#combined-tick-order]`) and core parallel/SIMD physics algorithms (`Dual Quad-BVH`, `DSU` islands, TGS Soft, central friction, island restitution).
> - **Level 4 (§6–§7):** Generic Capability Inventory and Game-Grade Numerical Envelope.

Under [Architecture & Isolation](architecture-and-isolation.md), zero external physics libraries, zero element-specific branches, and zero duplicate mechanisms for the same outcome exist. *(Open `ENGINE-*` completion stories are tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status).)*

---

## 1. Platform Authority & Lock-Free Worker Concurrency

- **Dedicated Simulation Worker (`CuriousContraptions.Simulation`, WASM Threads + `wasm-simd128`):** Built with Full-AOT (`LLVMOnly`), `WasmEnableThreads`, and 128-bit SIMD (`wasm-simd128`) over shared WASM linear memory under mandatory `crossOriginIsolated`. All physics, broadphase, narrowphase, constraints, multi-domain networks, and discrete controllers execute in compiled C# WASM across a deterministic island worker pool (`1..N` threads committed in canonical island order); `worker.ts`/`worker.js` is purely runtime bootstrap and envelope forwarding.
- **Parallel One-Way Execution:** Simulation executes concurrently with `clock-master.js` (lock-free clock probes), the 60 Hz `Animation.Worker` (cosmetic evaluators), and the universal **WebGL 2 / WebGPU** GPU-instanced renderer (`ENGINE-INSTANCED-RENDERING`). Physics commits unilaterally (`ENGINE-ONE-WAY-INSTALL`) into zero-copy shared memory (`WorkshopPoseRing`, `EventRing`) with zero producer byte copies, zero GPU readbacks (`mapAsync`), and no compute-shader or `shader-f16` dependencies. Unisolated browsers refuse execution explicitly before `Run` with zero single-thread fallback.

---

<a id="compilation-model"></a>
## 2. Tri-Graph Compilation & Parallel Physics Design

```text
+-------------------------------------------------------------------------------+
|               1. LOGICAL MACHINE GRAPH (Main Thread C# & UI)                  |
|  Placed parts, package-local ports, connections, schemas/workshop_wire.fbs    |
+---------------------------------------+---------------------------------------+
                                        | Atomic Compile-at-Run
                                        v
+-------------------------------------------------------------------------------+
|               2. PHYSICS GRAPH (WASM Threads + SIMD128 SoA Core)              |
|  64-byte Aligned Shared-Memory SoA Columns | Batched Dual Quad-BVH            |
|  DSU Parallel Islands & Sleeping | 4-Lane Narrowphase | TGS Soft 480 Hz       |
+---------------------------------------+---------------------------------------+
                                        | Zero-Copy Derived PoseRing & EventRing
                                        v
+-------------------------------------------------------------------------------+
|               3. RENDERING GRAPH (Main Thread + 60 Hz Animation Worker)       |
|  Sealed Descriptors -> Display Interpolation -> WebGL 2 / WebGPU Instancing   |
+-------------------------------------------------------------------------------+
```

### Parallel & Vector Data Principles (`f32x4` SoA & Island Parallelism)
1. **SIMD Vectorization (`Vector128<float>` / `f32x4`):**
   - Body poses, velocities, inverse mass/inertia operands, 4-child transposed `Quad-BVH` AABB bounds (`f32x4` + `i32x4.bitmask`), 4-lane narrowphase across all solid shape pairs (`Sphere`, `Box`, `Plane`, `Cylinder`, and extruded convex profiles), 4-row TGS Soft contact/joint constraint solves, and proportional energy allocations execute vectorized over 64-byte-aligned columnar arrays (`ENGINE-SOA-SIMD`). Pairs involving revolved hollow SDFs execute cleanly ahead of/beside vectorized lanes without hidden branching.
2. **Disjoint Island Parallelism (`ENGINE-ISLANDS-SLEEP`, `ENGINE-PARALLEL-ISLANDS`):**
   - Union-Find (`DSU`) with path compression partitions dynamic bodies linked by active contacts, joints, transmissions, and tensile spans into independent islands while leaving static anchors (`Static`) unmerged.
   - Island rows pack contiguously inside shared-memory SoA tables so the bounded worker pool (`1..N` threads, thread count `1` uses the identical path) solves islands concurrently without cross-thread locks or atomics, committing results in canonical island order (`ENGINE-WASM-THREADS`). Continuous-work and drive-budget replays execute strictly within the affected island rather than resetting or re-stepping unrelated world islands.
3. **Cache-Locality & Zero Steady-State Allocation (`ENGINE-TICK-ALLOCATION`):**
   - World tables compile once at `Run` and persist directly across ticks (zero per-tick AoS copy/unpack or managed contact allocations). Mutable scratch spans (`Scratch<T>`) start at category defaults and grow geometrically at `75%` watermarks prior to epoch commit.

### Single-Mechanism Rule (No Dual Paths)
- **Linear & rotary actuation:** Exclusively TGS Soft `Prismatic`, `Revolute`, `Fixed`, and `Spherical` joint constraints and drives ([Constraints & Drives](constraints-drives-and-transmissions.md))—never direct velocity overwrites or teleportation.
- **Belt surfaces:** Exclusively `DrivenSurface` reading a bound coordinate (`g * qdot * direction`)—never a second surface velocity motor.
- **Spatial guidance vs Deformable beds:** Spatial fields use `FieldForce` / `PlanarGuide`; deformable elastic beds use sparse `CompliantSurface` engagements.
- **Real-time poses vs Step telemetry:** Display interpolation reads directly from zero-copy `WorkshopPoseRing` (`PoseReader` / `ENGINE-WIRE-ABI`); committed `WorkshopRead` / telemetry inspection uses `schemas/workshop_wire.fbs` FlatBuffers structures.

<a id="zero-element-assumptions-physics"></a>
### Zero Element Assumptions & Forward-Only Deletion
Nothing inside compilation or physics kernels branches on element identity, infers hinges from body ordinals, picks first-matching drives/surfaces, or retains hand-coded byte layouts or version checks.

---

<a id="numeric-representation"></a>
<a id="numeric-representation-and-precision"></a>
## 3. Numeric Representation, SoA Memory & Batched Spatial Queries

All authoritative coordinates, velocities, parameters, and impulses use **IEEE-754 single-precision floating-point (`f32`)**.

### 3.1 Canonical Precision Rules
- **Arithmetic:** `f32` (24-bit mantissa, $\approx 7.2$ decimal digits) matching WASM `f32x4`. Default gravity $= 9.81\text{ m/s}^2$ (scene-configurable field $[1.0, 16.0]\text{ m/s}^2$); principal inertia admitted in $[2^{-32}, 2^{19})\text{ kg}\cdot\text{m}^2$ within $6\cdot 2^{-24}$ relative tolerance.
- **Time (`PhysicalTime`):** `u64` 480 Hz ordinal plus bounded `f32` phase in $[-2048, 2048)$ (`4096` units/ordinal; ordinal `0` non-negative phase). External clocks subtract signed `I64` nanoseconds before scaling.
- **Spatial Precision (`CellOrigin` + `LocalPosition`):** Construction coordinates pair `CellScale.Metres = -4` (`CellOrigin I32×3` in $[-1024, 1024]$, $1\text{ cell} = 1/16\text{ m}$) with `LocalPosition f32×3` in $[-0.5, 0.5)$, decoding to world metres via $\mathbf{p} = (\mathbf{Cell} + \mathbf{Local}) / 16.0 \in [-64, +64]\text{ m}$.
- **Velocity Bounds:** Clamped **twice per substep** (after Solve integration and after Relax + Restitution) to $(1 - 2^{-20}) \times 64\text{ m/s}$ linear and $(1 - 2^{-20}) \times 128\text{ rad/s}$ angular (`SpeedClamp`, `SpinClamp`) so `f32` squared norms remain finite and non-overflowing.

<a id="precision-status"></a>
### 3.2 Shared-Memory SoA Layout (`ENGINE-SOA-SIMD`) & Zero-Copy Wire Boundaries (`ENGINE-WIRE-ABI`)
- **Persistent Columnar SoA Tables:** Compiled directly at `Run` inside shared WASM linear memory with **64-byte cache-line alignment** across separate flat columns (`posX/Y/Z + invMass`, `rotX/Y/Z/W`, `velX/Y/Z + linearDrag`, `angVelX/Y/Z + flags`, principal axes/inertia, colliders, materials, constraints, sensors, domain nodes, and contiguous island slices). Tables keep logical entity counts cleanly across ticks with zero per-tick AoS unpack/repack overhead.
- **Compiled Wire & Ring Structs (`schemas/workshop_wire.fbs`):** Every record crossing the authoring/worker boundary or shared ring (`CompiledScene`, `WorkshopCommand`, `WorkshopResponse`, `WorkshopPoseRing` header + pose/velocity/motion pieces, `EventRing`, `WorkshopClockRing`, `ScheduleControl`, trace records) is declared **once** in version-free FlatBuffers (`schemas/workshop_wire.fbs`) and generated via pinned `flatc` (`25.2.10`). Shared rings write generated `struct` fields directly in place via whole-word atomics—zero hand-coded byte offsets or opaque blobs (`motion: [uint8]`).
- **Derived Multi-Buffered Pose Ring:** Slot count derives from maximum tick rate and display delay ($\ge \text{delayTicks}_{\max} + 2\text{ bracket slots} + 1\text{ write slot}$: `4`/`5`/`7` slots at `60`/`120`/`240 Hz` for `16.67 ms` delay). Header stores `(sequence, timestamp, epoch, tick, bodyCount)`; body records carry `(pose, linearVelocity, angularVelocity, motion/bracket info, bodyId)`. Simulation writes directly from SoA columns; Renderer and Animation read lock-free with zero heap allocations.

### 3.3 Single Batched Spatial Query Interface (`ENGINE-SPATIAL-QUERIES`)
All subsystems share **one** zero-allocation batched query API over the persistent Dual Quad-BVH, writing outputs directly into caller-provided spans (zero per-hit delegates or list allocations):
1. **Box overlap:** Active dynamic/static colliders intersecting a query AABB in canonical order.
2. **Shape against region:** All colliders intersecting a box, cylinder, or cone region (guides, compliant sampling, field forces, residence sensors, chamber occupancy/clearance, fluid/granular apertures, cut blades).
3. **Point containment:** Exact collider containment tests at query points.
4. **Ordered crossing segment cast:** Directed ray/segment crossings across all admitted shapes (spheres, boxes, planes, cylinders, hollow SDFs, extruded profiles) sorted strictly along ray parameter $t \in [0, 1]$ (`Airflow`, `Optical`, `Acoustic`, `Radiation`, `Blast`, fluid/strand validation).

---

<a id="solver-model"></a>
<a id="solver-model-and-scalable-mechanics"></a>
## 4. Single-Tick Solver Pipeline (`480 Hz` Substeps)

The canonical cross-domain schedule executes in [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order):

```text
  [Tick Start: Signal DAG + dt-Scaled Supply / MNA Prep -> Acoustic Emission (tick n-1 poses)]
                 |
                 v
  [8, 4, or 2 × 480 Hz Mechanical Substeps (h = 1/480 s; 60 / 120 / 240 Hz commits)]
     1. Gas -> Liquid -> Granular -> Proportional Supply Grants (power_limit * dt) & Field Forces
     2. Island-Confined Drive/Work Trials, Guides, Compliant Membranes, Gravity + exp(-c*h) Linear/Angular Drag
     3. Dual Persistent Quad-BVH Broadphase + Canonical Pair Sorting (min(A,B), max(A,B), FeatureId)
     4. 4-Lane SIMD Solid / Hollow SDF Narrowphase + Speculative Swept CCD
     5. DSU Island Partitioning & Sleep Culling + Complete FeatureSetKey Warm-Start
     6. Parallel Island Pool: Box2D v3 TGS Soft Solve + Central Friction Patches + Rolling Resistance -> Integrate & Clamp 1
     7. Unbiased Relax Sweeps (Stabilisation Rigid; Declared Springs Active)
     8. Full-Island Restitution Block Solve (No 8-Point Cut / No Upward-Normal Filter) + Group Energy Cap + Clamp 2
     9. Substep Commits, Occurrences (Blasts, Cuts, Fracture Fragment Replacement in Breaking Substep)
                 |
                 v
  [Post-Substep: Optical Ray & Grouped Ionizing Radiation Solve -> Thermal Exchange, Phase & Burn]
                 |
                 v
  [Sensors & Unilateral Commit: In-Tick Frame Sensors, Indexed Contacts -> Shared-Memory PoseRing, EventRing, WorkshopRead]
```

---

<a id="modern-engine-patterns"></a>
## 5. Core In-Engine Physics Patterns & Algorithms

### 5.1 Dual Persistent Transposed 4-Wide Quad-BVH (`ENGINE-SPATIAL-QUERIES`)
1. **Static vs Dynamic Separation:** Non-moving geometry resides in a cold Static Quad-BVH built once at `Run` with SAH rotations (`±100 m` static plane bounds oriented along the plane normal); dynamic bodies reside in a Dynamic Quad-BVH expanded by velocity and spin reach:
   $$\mathbf{AABB}_{\text{fat}} = \left[ \mathbf{p}_{\min} - (|\mathbf{v}|h + \text{spinReach} + s_{\text{slop}}), \; \mathbf{p}_{\max} + (|\mathbf{v}|h + \text{spinReach} + s_{\text{slop}}) \right]$$
   Nodes inside their fat box skip refitting completely. Compiled body-to-collider ranges and compiled jointed-pair sets skip self/jointed scans.
2. **Transposed 4-Child SIMD Layout (`f32x4`):** Inner nodes store 4 child AABBs transposed ($\mathbf{min}_x, \mathbf{max}_x, \mathbf{min}_y, \mathbf{max}_y, \mathbf{min}_z, \mathbf{max}_z$), testing all 4 children simultaneously via `f32x4` bounds and `i32x4.bitmask` ($O(\log_4 N)$ traversal).

### 5.2 4-Lane Narrowphase, Hollow SDFs & Speculative CCD
1. **Closed-Form Solid Primitives (Zero GJK/EPA/MPR):** `Sphere–Sphere/Box/Plane`, `Box–Plane/Box` (15-axis SAT + reference-face clipping), solid `Cylinder` (`local +Y` support $h|\mathbf{u}\cdot\mathbf{a}| + r\sqrt{1 - (\mathbf{u}\cdot\mathbf{a})^2}$, axial $mr^2/2$ & transverse $m(3r^2 + w^2)/12$ inertia, 4-point cap manifolds for $|\mathbf{n}\cdot\mathbf{a}| \ge 0.98$, generator stretches, fixed `SegmentSteps = 24`, `RimSamples = 16`, `RimSteps = 16`), and **extruded convex profiles** (`ENGINE-PROFILE-COLLIDER`) execute 4-wide where solid-pair grouped (`ENGINE-SOA-SIMD`).
2. **Exact Hollow SDFs:** `Tube`, `Frustum`, and `Torus` (static and dynamic) execute through [Hollow SDF Geometry](hollow-sdf-geometry.md) (`HollowSolid`, `HollowContactQuery`, and `RemoveInternalHollowEdges`).
3. **4-Point Manifold Reduction:** Patches reduce deterministically per normal block to: (1) deepest point, (2) farthest from #1, (3) max triangle area, (4) max quad area/span (compound bodies retain independent 4-point blocks).
4. **Speculative CCD & Tunneling:** Pairs within $0.004\text{ m} + (|\Delta\mathbf{v}| + \text{spinReach})h$ allocate speculative constraints targeting $-g/h$. Spheres closing within two substeps run conservative advancement ($\le 4$ probes), while non-sphere shapes use the general swept test in the shared segment cast (`ENGINE-TUNNEL-QUALIFICATION`) so fast bodies ($64\text{ m/s}$) never tunnel `1 cm` barriers.

### 5.3 DSU Islands, Sleeping & Canonical Ordering (`ENGINE-ISLANDS-SLEEP`)
- Union-Find (`DSU`) with path compression partitions dynamic bodies connected by active contacts, joints, transmissions, and tensile spans into independent islands while leaving static bodies unmerged.
- **Sleeping State Machine:** Islands with $\|\mathbf{v}\| < 0.01\text{ m/s}$ and $\|\boldsymbol{\omega}\| < 0.02\text{ rad/s}$ for $> 0.5\text{ s}$ enter sleep (0 ms mechanical solver cost), waking immediately on contact with an awake body, drive/supply change, force region/airflow, request, cut, fracture, or fluid/granular load change. **Thermal links, residence/aperture sensors, triggers, timers, and stores remain active while mechanical islands sleep.**
- **Canonical Ordering:** Candidate pairs sort strictly by $(\min(A, B), \max(A, B), \text{FeatureId})$ so solver accumulation is independent of traversal order.

### 5.4 Symplectic Euler Integration & Principal-Frame Inertia
- **Symplectic Update (480 Hz):** $\mathbf{v}_{t+h} = \mathbf{v}_t + \mathbf{M}^{-1}\mathbf{F}_{\text{ext}}h + \mathbf{M}^{-1}\mathbf{J}^T\boldsymbol{\lambda}$, $\mathbf{x}_{t+h} = \mathbf{x}_t + \mathbf{v}_{t+h}h$.
- **Exact Exponential Drag:** $\mathbf{v} \leftarrow \mathbf{v}\,e^{-c\,\Delta t}$ after gravity each substep (plus optional pressure-scaled ambient linear/angular drag).
- **Principal-Frame Inertia Factorization & Exact Quaternions:** Inverse inertia applies along cached world principal axes ($\sum \mathbf{a}_k I_k^{-1}(\mathbf{a}_k \cdot \boldsymbol{\tau})$), avoiding anisotropic cancellation; tick-local relative quaternions integrate exact small-angle rotations ($\Delta\mathbf{q}\,\mathbf{q}_{\text{rel}}$, $\mathbf{q} = \text{Normalize}(\mathbf{q}_{\text{rel}}\,\mathbf{q}_{\text{start}})$ via `Quaternion.Normalize`).

<a id="6-unified-compliant-soft-constraints-spring-damper-formulation"></a>
### 5.5 TGS Soft Constraints, Normal Slop Band & Solve/Relax Rules
$$\beta = \frac{h\omega}{2\zeta + h\omega}, \qquad \gamma = \frac{1}{h\,m_{\text{eff}}(2\zeta\omega + h\omega^2)}, \qquad \mathbf{M}_{\text{eff}} = \left(\mathbf{J}\mathbf{M}^{-1}\mathbf{J}^T + \gamma\right)^{-1}$$
$$\Delta\boldsymbol{\lambda} = -\mathbf{M}_{\text{eff}}\left(\mathbf{J}\mathbf{v} + \frac{\beta}{h}C + \gamma\boldsymbol{\lambda}_{\text{total}}\right)$$
- **Solve vs Relax:** Stabilisation softness ($60\text{ Hz}, \zeta = 10$ on contacts and ropes) applies **only in Solve**, running rigid unbiased ($\gamma = 0, \beta = 0$) in **Relax** so compliance sag never creates false travel/work on joints or ropes. Declared springs (`Prismatic.Spring`, `Revolute.Axial`) keep softness active in both passes.
- **`NormalBranch` Slop Band:** For $s = \text{separation} + 0.2\text{ mm}$, solve rigidly when $s > 0$ outside soft manifolds, or soft with $-0.012\text{ m/s}$ recovery cap inside, eliminating rigid-ledge walking.
- **Equilibrated Active-Set Solver:** Pivot threshold $64\cdot 2^{-24}$, residual tolerance $64\cdot 2^{-24}\max(s_{\text{slop}}/h, |b|_{\max}, \|\mathbf{K}\mathbf{z}\|_\infty)$.

### 5.6 Central Friction, Rolling Resistance & Island Restitution
1. **Central Friction Patches (`ContactFeatureIdentity`):** Co-planar contacts on the same pair ($\le 128\,\text{ulp}$ normal agreement, $\text{span}\cdot\|\Delta\mathbf{n}\| \le s_{\text{slop}}$) share one unweighted centroid + RMS tangent radius $r$, solving two tangents + twist $r\omega_{\text{rel}}$ inside $\lambda_1^2 + \lambda_2^2 + \lambda_3^2 \le (\mu N)^2$ via cyclic Jacobi ($\le 12$ sweeps) + 32-step PSD bisection (no radial projection).
2. **Rolling Resistance:** Sphere and curved-cylinder side manifolds append one non-warm-started rolling row bounded by $C_{rr}\,r\sum\lambda_N$, strictly projected along the tangent rolling axes (`EveryAxisSupportPoint`).
3. **Feature Warm-Starting (`ContactFeatureSetKey`):** Warm-starts normal/friction accumulators only when sorted complete feature/patch membership matches the prior substep.
4. **Island-Wide Supported-Impact Restitution:** Collects bouncing contacts ($v_n > \max(\text{threshold}_A, \text{threshold}_B)$) and active support manifolds across the whole island (**no 8-point cut and no upward-normal filter**), solving exact active-set block targets (`-e * approach`, `0` support), one post-bounce friction/rolling pass, and per-group kinetic-energy cap $\le \max(E_{\text{relaxed}}, E_{\text{pre-solve}})$.

<a id="8-demand-grown-reusable-scratch-and-scene-buffers"></a>
### 5.7 Demand-Grown Zero-Allocation Buffers
SoA islands, BVH nodes, sparse capability engagement tables (`CompliantEngagement`), `Scratch<T>` pools, pose slots, and event slots (`32` default) grow geometrically at `75%` watermarks from actual observed demand (never worst-case Cartesian reservations), committing replacement buffers atomically prior to epoch swaps (`ENGINE-TICK-ALLOCATION`, `ENGINE-CAPABILITY-INSTANCES`).

---

<a id="capability-inventory"></a>
## 6. Generic Capability Inventory

Every element instantiates subsets of these shared capabilities purely from declaration data:

| Capability | Declared Data | Shared Execution Kernel |
| :--- | :--- | :--- |
| **Rigid Body** | Mass, COM, principal frame & inertia, pose, velocity, `LinearDrag`, `MotionKind` (`Static`/`Dynamic`) | 480 Hz Symplectic Euler, exact exponential drag, tick-local quaternions |
| **Colliders & Shapes** | `Sphere`, `Box`, `Plane`, `Cylinder`, hollow `Tube`/`Frustum`/`Torus`, extruded convex profile (`ENGINE-PROFILE-COLLIDER`), solid `ConnectionMaterial` strands, `TargetMask` | Closed-form 4-lane analytic/SAT manifolds + exact hollow SDFs; invalid kinds reject atomically |
| **Materials** | `Restitution`, `BounceThreshold`, `Friction`, `RollingResistance` | Geometric-mean friction, product restitution, max threshold, rolling row |
| **Constraints & Drives** | `Prismatic`, `Revolute` (vel + pos drives), `Fixed`, `Spherical`, `MechanicalTransmission` & `ConnectionMaterial` links, `TensileSpan`, `DrivenSurface`, sparse `CompliantSurface`, `AssemblyJoint`, `FractureLimit` | Shared TGS Soft island solver + reciprocal belt surface + compliant membrane friction + same-substep fracture fragments |
| **Force Regions & Fields** | Scene gravity ($1\text{–}16\text{ m/s}^2$), `FieldForce` (box/cyl constant/point), `PlanarGuide`, conical `Airflow` (diverging/converging + reaction + angular drag), `Buoyancy` | Combined acceleration field evaluation (`|gravity + ambient load| <= 16 m/s²`; body bound `<= 64 m/s²`) |
| **Sensors & Triggers** | Indexed `ResidenceSensor`, frame-relative `AperturePassage`, `ContactLoadSensor`, `OrientationSensor`, arbitrary-pair `Trigger`, `IntegrityObserver`, `CoordinateTravel`, begin/end touch, domain gauges | Substep-endpoint / tick predicates → `WorkshopRead` & SPMC `EventRing` |
| **Finite Stores & Networks** | `ElectricalSource` + MNA, `EnergyStore`, `ContactWork`, `GasStore` + `GasNetwork`, `LiquidReservoir`, `Granular` stores/piles, `ThermalStore` / fuel / burn / blast, `Optical`, `Acoustic`, `Radiation`, `SurfaceState` | Staged `[EL-176#combined-tick-order]` domain solvers & conservative `f32` bulk/remainder settlement |

---

<a id="game-grade-envelope"></a>
## 7. Game-Grade Numerical Envelope

The engine enforces **clamp-or-continue** resilience—clamping bounded quantities or discarding non-finite candidates without halting simulation. Apply [Testing Guidance](../testing-guidance.md#float-comparison-and-effort-rules) for tolerance selection.

| Physical Quantity | Permissible Envelope | Runtime Recovery Behavior |
| :--- | :--- | :--- |
| **Contact Slop** | Resting penetration $\le 0.5\text{ mm}$; temporary penetration $\le 5\%$ of min body extent | Resolved smoothly via compliant $\gamma$ and $0.012\text{ m/s}$ recovery cap |
| **Normal Velocity Residual** | Post-impulse approach $\ge 0$ | Approach $\le$ pair threshold stays resting contact |
| **Max Speeds** | Linear $\le 64\text{ m/s}$; angular $\le 128\text{ rad/s}$ | Clamped twice per substep to $(1 - 2^{-20})$ of bound |
| **Drag & Rolling** | Free-flight follows $v_0 e^{-ct}$ within $1\%$ (60/120/240 Hz); rolling slows smoothly | No artificial rest-velocity snapping; rolling row opposes rolling axes |
| **Orientation** | $\|\mathbf{q}\| - 1 \le 10^{-4}$ | Renormalized every substep via tick-local `Quaternion.Normalize` |
| **Stability** | Resting faces/cylinders stable; cap-rocking cylinders non-increasing energy/impact | `NormalBranch` slop band prevents rigid-ledge walking |
| **Non-Finite** | `NaN` / $\pm\infty$ candidate state | Discards candidate, retains prior committed pose without fault |
| **Tunneling** | Zero penetration through $\ge 1\text{ cm}$ barriers up to $64\text{ m/s}$ (`ENGINE-TUNNEL-QUALIFICATION`) | 480 Hz substeps + velocity-expanded speculative & swept CCD |
| **Energy Conservation** | $\Delta K_{\text{system}} \le E_{\text{store}}$ (`StorePayment`/`SourcePayment`); restitution $\le \max(E_{\text{relaxed}}, E_{\text{pre-solve}})$; slop gain $\le \sum mgs_{\text{slop}}$ | Proportional power scaling + restitution group cap |
| **Crossing & Hollow Bounds** | Substep frame-relative crossing (`ENGINE-SENSOR-VOLUMES`); near-origin SDF $\le 10^{-5}\text{ m}$; mesh vs SDF $\le 5\text{ mm}$ | `HollowSolid` / `RemoveInternalHollowEdges` |

# High-Performance WASM SIMD Physics Core & Memory Layout

This document defines the **parallel, data-oriented WASM SIMD128 IEEE-754 `f32` physics engine** for Curious Contraptions. It is engineered to simulate hundreds of concurrent multi-domain bodies with zero steady-state allocations at fixed **480 Hz** substeps ($h = 1/480\text{ s}$; `8`, **4**, or `2` substeps per `60` / **120** default / `240 Hz` committed tick).

> **Progressive Disclosure Guide:**
> - **Level 1 (§1–§2):** Web Worker concurrency, Tri-Graph boundaries, data-oriented SoA/SIMD design, and single-mechanism invariants.
> - **Level 2 (§3):** Canonical `f32` precision, Compiled World ABI (`PhysicsGpuAbi` / `PhysicsWorldLayout`), worker execution arrays, and wire/ring distinction.
> - **Level 3 (§4–§5):** Staged tick pipeline (`combined tick order`) and core parallel/SIMD physics algorithms.
> - **Level 4 (§6–§7):** Generic Capability Inventory and Game-Grade Numerical Envelope.

Under [Architecture & Isolation](architecture-and-isolation.md), **strictly zero external physics libraries** (no Box2D, Jolt, Rapier, or PhysX), **zero element-specific branches**, and **zero duplicate mechanisms for the same outcome** exist. *(Target-vs-today implementation status for `ENGINE-*` stories is tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status).)*

---

## 1. Platform Authority & Lock-Free Worker Concurrency

- **Dedicated Simulation Worker (`CuriousContraptions.Simulation`):** All physics, broadphase, narrowphase, constraints, multi-domain networks, and discrete controllers execute in compiled C# WebAssembly with 128-bit SIMD (`wasm-simd128`) on its own OS worker thread (`worker.ts` / `worker.js` is purely runtime startup and typed byte transport).
- **Parallel Execution Model:** Simulation runs concurrently with `clock-master.js` (lock-free clock probes), the 60 Hz `Animation.Worker` (cosmetic evaluators), and the main-thread **WebGL 2** renderer (**WebGPU** + GPU instanced draw batches: `ENGINE-INSTANCED-RENDERING` target). Data flows strictly one-way via lock-free `SharedArrayBuffer` rings (`WorkshopPoseRing`, `EventRing`, `WorkshopClockRing`) with zero synchronous GPU readbacks (`mapAsync`) and no optional `shader-f16` or compute-shader dependencies.

---

<a id="compilation-model"></a>
## 2. Tri-Graph Compilation & Parallel Physics Design

```text
+-------------------------------------------------------------------------------+
|               1. LOGICAL MACHINE GRAPH (Main Thread C# & UI)                  |
|  Placed parts, package-local ports, connections, version-free FlatBuffers     |
+---------------------------------------+---------------------------------------+
                                        | Atomic Compile-at-Run
                                        v
+-------------------------------------------------------------------------------+
|               2. PHYSICS GRAPH (WASM SIMD128 Execution Core)                  |
|  Compiled World ABI (144 B Header + Tables) -> Target: Aligned SIMD SoA Arrays|
|  Dynamic AABB BVH (Quad-BVH target) | DSU Islands (target) | TGS Soft 480 Hz  |
+---------------------------------------+---------------------------------------+
                                        | SharedArrayBuffer Pose Ring (ENGINE-WIRE-ABI)
                                        v
+-------------------------------------------------------------------------------+
|               3. RENDERING GRAPH (Main Thread + 60 Hz Animation Worker)       |
|  Sole-writer bindings -> WebGL 2 (Target: WebGPU GPU Instanced Draw Batches)  |
+-------------------------------------------------------------------------------+
```

### Parallel & Vector Data Principles
1. **SIMD Vectorization (`f32x4`):** Evaluates `Revolute`/`Prismatic` rows 4-wide today (`RevoluteConstraintSolver`, `PrismaticConstraintSolver`), extending to transposed 4-child Quad-BVH bounds (`ENGINE-SPATIAL-QUERIES`) and 4-point contact manifold blocks (`ENGINE-SOA-SIMD`) in 128-bit `f32x4` lanes.
2. **Disjoint Island Parallelism (`ENGINE-ISLANDS-SLEEP` / `ENGINE-PARALLEL-ISLANDS` target):** Union-Find (`DSU`) partitions dynamic bodies connected by active contacts and constraints into independent simulation islands with zero mutable cross-island aliasing.
3. **Cache-Locality & Zero Allocation (`ENGINE-TICK-ALLOCATION`):** Hot worker loops minimize scratch churn via contiguous value arrays and demand-grown reusable scratch spans (`WorkshopPhysicsEngine.Scratch<T>`).

### Single-Mechanism Rule (No Dual Paths)
- **Linear & rotary actuation:** Exclusively TGS Soft `Prismatic` (8 rows) & `Revolute` (10 rows) joint drives ([Constraints & Drives](constraints-drives-and-transmissions.md))—never direct velocity overwrites or teleportation.
- **Belt surfaces:** Exclusively `DrivenSurface` reading a bound `Revolute` shaft (`g * qdot * direction`)—never a second surface velocity motor.
- **Spatial guidance vs Deformable beds:** Spatial fields use `PlanarGuide` / domain force regions; deformable surfaces use `CompliantSurface`.
- **Real-time poses vs Step telemetry:** Display interpolation targets `WorkshopPoseRing` (`ENGINE-WIRE-ABI`); `PhysicsBodyWire` (`96 B`) / `PhysicsMotionRead` (`80 B` substep pieces) supply committed read/trace inspection in `WorkshopRead`.

<a id="zero-element-assumptions-physics"></a>
### Zero Element Assumptions & Forward-Only Deletion
Nothing inside compilation or physics kernels branches on element identity, infers hinges from body ordinals, picks first-matching drives/surfaces, or retains legacy code paths or version numbers. See [Architecture & Isolation](architecture-and-isolation.md#current-status).

---

<a id="numeric-representation"></a>
<a id="numeric-representation-and-precision"></a>
## 3. Numeric Representation, World ABI & Worker Memory

All authoritative coordinates, velocities, parameters, and impulses use **IEEE-754 single-precision floating-point (`f32`)**.

### 3.1 Canonical Precision Rules
- **Arithmetic:** `f32` (24-bit mantissa, $\approx 7.2$ decimal digits) matching WASM `f32x4`. Gravity $= 9.81\text{ m/s}^2$; principal inertia admitted in $[2^{-32}, 2^{19})\text{ kg}\cdot\text{m}^2$ within $6\cdot 2^{-24}$ relative tolerance.
- **Time (`PhysicalTime`):** `u64` 480 Hz ordinal plus bounded `f32` phase in $[-2048, 2048)$ (`4096` units/ordinal; ordinal `0` non-negative phase). External clocks subtract signed `I64` nanoseconds before scaling.
- **Spatial Precision (`Cell` + `Local`):** Construction coordinates combine `I32×3` cell indices with `f32` local remainders across $[-64, 64]\text{ m}$.
- **Velocity Bounds:** Clamped **twice per substep** (before integration and after relax + restitution) to $(1 - 2^{-20}) \times 64\text{ m/s}$ linear and $(1 - 2^{-20}) \times 128\text{ rad/s}$ angular so `f32` squared norms stay strictly within bounds.

<a id="precision-status"></a>
### 3.2 Compiled World ABI (`PhysicsGpuAbi` & `PhysicsWorldLayout`)
Every compiled world carries **zero version fields** and exact dynamic counts (`PhysicsWorldLayout` derives all byte offsets purely from the 144 B Header). Structural validation rejects mismatched byte counts, nonzero reserved padding, undefined enums, or non-finite values atomically:

| Table | Width | Canonical Contiguous Layout |
| :--- | :--- | :--- |
| **World Header** | `144 B` | `Reserved=0` (+0), `Status` (+4), `Failure` (+8), population counts (+12..28, +96..136), `Epoch` (+32), `Tick` (+40), `Cadence` (+48), `PhysicalProfile` (+52), `Revision` (+56), `DocumentId` (+64..79), `NextIdentity` (+80), `SourceOrdinal` (+88), `CapturedCount` (+92) |
| **Body** | `160 B` | `Identity U64` (+0), `MotionKind U32` (+8), `Cell I32×3` (+16), `Local f32×3` (+32), `Rotation f32×4` (+48), `Velocity f32×3` (+64), `AngularVelocity f32×3` (+76), `Mass f32` (+88), `Drag f32` (+92), `Gravity f32×3` (+96), `CentreOfMass f32×3` (+108), `PrincipalFrame f32×4` (+120), `PrincipalInertia f32×3` (+136) |
| **Collider** | `96 B` | `Identity U64` (+0), `BodySlot U32` (+8), shape discriminant (`Sphere`, `Box`, `Plane`, `Cylinder`, hollow `Tube`/`Frustum`/`Torus`), material slot, local pose, extents/SDF parameters, `TargetSelector` |
| **Material** | `32 B` | `Restitution`, `BounceThreshold`, `StaticFriction`, `DynamicFriction`, `RollingResistance` (`f32`) |
| **Sensors, Guides & Work** | `96 B` / `64 B` / `40 B` | `ResidenceSensor` (`96 B`), `PlanarGuide` (`96 B`), `Trigger` (`64 B`), `ContactWork` (`64 B`), `OrientationSensor` (`64 B`: ref quat +16, `cos(θ/2)`, sticky state), `ContactLoadSensor`, `WorkOccurrence` (`40 B`) |
| **Electrical** | `64 B` / `16 B` | `ElectricalSource` (`64 B`), `ElectricalBinding` (`16 B`: source slot → storage slot) |
| **Joints, Transmissions & Surfaces** | `160 B` / `176 B` / `208 B` / `64 B` | `Prismatic` (`160 B`, 8 rows + 20 B `PrismaticDrive`), `Revolute` (`176 B`, 10 rows + 8 B `RevoluteDrive`), `MechanicalTransmission` (`208 B`), `TensileSpan`, `CompliantSurface` (`64 B`), `DrivenSurface` |

### 3.3 Worker Execution Storage vs Pose Ring & Telemetry
- **Worker Solver Arrays:** Admission unpacks ABI tables into worker body storage, `WorkshopDynamicBvh` trees (Dual Quad-BVH target: `ENGINE-SPATIAL-QUERIES`), contact manifolds, and `Scratch<T>` pools (aligned `f32x4` SoA target: `ENGINE-SOA-SIMD`).
- **Pose Ring (`WorkshopPoseRing`):** Lock-free `SharedArrayBuffer` (`16 B header + capacity × 64 B PoseRingBody`: `px/py/pz`, `qx/qy/qz/qw`, `vx/vy/vz`, `flags`, `GpuBodyId` at +48; multi-buffered derived depth & zero-copy writer/reader under `ENGINE-WIRE-ABI` / `ENGINE-WASM-THREADS`).
- **Snapshot & Step Trace (`WorkshopRead`):** `PhysicsBodyWire` (`96 B`: `local +20`, `rot +32`, `com +48`, `vel +60`, `ang +72`), `PhysicsMotionRead` (`80 B` whole-substep polynomial pieces: `owner U64` +0, start/end ordinals +8/12, COM cell +16, rem +28, start rot +40, vel +56, ang vel +68), and `PhysicsCaptureRead` (`32 B`, target +8) deliver deterministic read/replay telemetry.

---

<a id="solver-model"></a>
<a id="solver-model-and-scalable-mechanics"></a>
## 4. Single-Tick Solver Pipeline (`480 Hz` Substeps)

The unified target tick order across all physical and signal domains is owned by [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order); inside mechanical execution:

```text
  [Device Prelude + Engine Prelude: timers, frozen endpoint contacts, supply routing, rope cuts, reads]
                 |
                 v
  [8, 4, or 2 × 480 Hz Mechanical Substeps (h = 1/480 s; 60 / 120 / 240 Hz commits)]
     1. Detached guides, sealed gas, prismatic motors, chambers, finite-work requests (substep 0), airflow, supply grants
     2. Continuous-work trials, guides, membranes, gravity & exact exp(-c*h) drag, motor replays
     3. BVH broadphase + Analytic / Hollow SDF narrowphase + 4-Pt reduction + Speculative CCD
     4. Target DSU Islands & Sleeping (ENGINE-ISLANDS-SLEEP) + Warm-Start (FeatureSetKey)
     5. Box2D v3 TGS Soft Solve + Central Friction Patches + Rolling Resistance -> Integrate & Clamp
     6. Unbiased Relax Sweeps (Normals rigid; Declared Springs active)
     7. Supported-Impact Restitution Block Solve + Group Energy Cap + Second Velocity Clamp
     8. Substep commits: constraints, travel, contact loads, integrity, contact obs, motion pieces
                 |
                 v
  [Post-Substep + Target Optical/Thermal Steps + Device Post-Physics]
     Chambers, clearances, residence/passage sensing, signal DAG, staged EventRing & WorkshopRead commit
```

*(Non-mechanical domain laws live in [Multi-Domain Simulation](multi-domain-simulation.md); discrete controllers and Event Ring publication in [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md).)*

---

<a id="modern-engine-patterns"></a>
## 5. Core In-Engine Physics Patterns & Algorithms

### 5.1 Dynamic AABB BVH Broadphase (`WorkshopDynamicBvh`)
1. **Target Transposed 4-Child SIMD Quad-BVH (`ENGINE-SPATIAL-QUERIES` / `ENGINE-SOA-SIMD`):** Inner nodes store 4 child AABBs in transposed `f32x4` vectors ($\mathbf{min}_x, \mathbf{max}_x, \mathbf{min}_y, \mathbf{max}_y, \mathbf{min}_z, \mathbf{max}_z$), testing all 4 children concurrently with `f32x4` bounds and `i32x4.bitmask` ($O(\log_4 N)$ traversal).
2. **Dual-Tree & Velocity Fattening:** Static Quad-BVH requires zero per-tick refit; Dynamic Quad-BVH skips refits while bodies stay inside their velocity/spin-fattened box (`±100 m` static plane bounds follow plane normal; today's binary BVH rebuilds per substep fattened by speed caps):
   $$\mathbf{AABB}_{\text{fat}} = \left[ \mathbf{p}_{\min} - (|\mathbf{v}|h + s_{\text{slop}}), \; \mathbf{p}_{\max} + (|\mathbf{v}|h + s_{\text{slop}}) \right]$$

### 5.2 Analytic & Hollow SDF Narrowphase + Speculative CCD
1. **Closed-Form Primitives (Zero GJK/EPA/MPR):** `Sphere–Sphere/Box/Plane`, `Box–Plane/Box` (15-axis SAT + reference-face clipping), and solid `Cylinder` (`local +Y` support $h|\mathbf{u}\cdot\mathbf{a}| + r\sqrt{1 - (\mathbf{u}\cdot\mathbf{a})^2}$, axial $mr^2/2$ and transverse $m(3r^2 + w^2)/12$ inertia, 4-point cap manifolds for $|\mathbf{n}\cdot\mathbf{a}| \ge 0.98$, generator stretches, fixed `SegmentSteps = 24`, `RimSamples = 16`, `RimSteps = 16`) execute via shape-pair dispatch. (`Capsule` and `Hull` proxies refuse at bundle time; extruded convex profiles belong to `ENGINE-PROFILE-COLLIDER`.)
2. **Exact Hollow SDFs:** `Tube`, `Frustum`, and `Torus` (static and dynamic) execute through [Hollow SDF Geometry](hollow-sdf-geometry.md) (`HollowSolid`, `HollowContactQuery`, and `RemoveInternalHollowEdges`).
3. **4-Point Manifold Reduction:** Patches reduce deterministically per normal block to: (1) deepest point, (2) farthest from #1, (3) max triangle area, (4) max quad area/span (compound bodies keep as many 4-point blocks as needed).
4. **Speculative CCD:** Pairs within $0.004\text{ m} + (|\Delta\mathbf{v}| + \text{spin reach})h$ allocate speculative constraints targeting $-g/h$. Spheres closing within two substeps run conservative advancement ($\le 4$ probes; non-sphere CCD qualification belongs to `ENGINE-TUNNEL-QUALIFICATION`).

### 5.3 DSU Islands, Sleeping & Canonical Ordering (`ENGINE-ISLANDS-SLEEP` / `ENGINE-SPATIAL-QUERIES`)
- Union-Find (`DSU`) with path compression partitions dynamic bodies connected by active contacts/joints into independent islands (replacing today's restitution-only union-finds and 8-point/upward-normal filters).
- **Sleeping State Machine:** Islands with $\|\mathbf{v}\| < 0.01\text{ m/s}$ and $\|\boldsymbol{\omega}\| < 0.02\text{ rad/s}$ for $> 0.5\text{ s}$ sleep cleanly while **non-mechanical timers, residence/aperture sensors, triggers, and stores stay active**.
- **Canonical Ordering:** Sort candidate pairs strictly by $(\min(A, B), \max(A, B), \text{FeatureId})$ so results remain invariant to traversal order.

### 5.4 Symplectic Euler Integration & Principal-Frame Inertia
- **Symplectic Update (480 Hz):** $\mathbf{v}_{t+h} = \mathbf{v}_t + \mathbf{M}^{-1}\mathbf{F}_{\text{ext}}h + \mathbf{M}^{-1}\mathbf{J}^T\boldsymbol{\lambda}$, $\mathbf{x}_{t+h} = \mathbf{x}_t + \mathbf{v}_{t+h}h$.
- **Exact Exponential Drag:** $\mathbf{v} \leftarrow \mathbf{v}\,e^{-c\,\Delta t}$ after gravity each substep (plus optional pressure-scaled ambient loads).
- **Principal-Frame Inertia Factorization & Exact Quaternions:** Inverse inertia acts along world principal axes; tick-local relative quaternions integrate exact small-angle rotations ($\Delta\mathbf{q}\,\mathbf{q}_{\text{rel}}$, $\mathbf{q} = \text{Normalize}(\mathbf{q}_{\text{rel}}\,\mathbf{q}_{\text{start}})$ via `Quaternion.Normalize`, avoiding approximate inverse square root).

<a id="6-unified-compliant-soft-constraints-spring-damper-formulation"></a>
### 5.5 TGS Soft Constraints, Normal Slop Band & Solve/Relax Rules
$$\beta = \frac{h\omega}{2\zeta + h\omega}, \qquad \gamma = \frac{1}{h\,m_{\text{eff}}(2\zeta\omega + h\omega^2)}, \qquad \mathbf{M}_{\text{eff}} = \left(\mathbf{J}\mathbf{M}^{-1}\mathbf{J}^T + \gamma\right)^{-1}$$
$$\Delta\boldsymbol{\lambda} = -\mathbf{M}_{\text{eff}}\left(\mathbf{J}\mathbf{v} + \frac{\beta}{h}C + \gamma\boldsymbol{\lambda}_{\text{total}}\right)$$
- **Solve vs Relax (`engine-tensile-drive-coupling`, 4 Nov 2026):** Stabilisation softness ($60\text{ Hz}, \zeta = 10$ on contacts and ropes) applies **only in Solve**, running rigid unbiased ($\gamma = 0, \beta = 0$) in **Relax** so compliance sag never creates false travel/work on joints or ropes. Declared springs (`Prismatic.Spring`, `Revolute.Axial`) keep softness active in both passes.
- **`NormalBranch` Slop Band:** For $s = \text{separation} + 0.2\text{ mm}$, solve rigidly when $s > 0$ outside soft manifolds, or soft with $-0.012\text{ m/s}$ recovery cap inside, eliminating rigid-ledge walking.
- **Equilibrated Active-Set Solver:** Pivot threshold $64\cdot 2^{-24}$, residual tolerance $64\cdot 2^{-24}\max(s_{\text{slop}}/h, |b|_{\max}, \|\mathbf{K}\mathbf{z}\|_\infty)$.

### 5.6 Central Friction, Rolling Resistance & Supported-Impact Restitution
1. **Central Friction Patches (`ContactFeatureIdentity`):** Co-planar contacts on the same pair ($\le 128\,\text{ulp}$ normal agreement, $\text{span}\cdot\|\Delta\mathbf{n}\| \le s_{\text{slop}}$) share one centroid + RMS tangent radius $r$, solving two tangents + twist $r\omega_{\text{rel}}$ inside $\lambda_1^2 + \lambda_2^2 + \lambda_3^2 \le (\mu N)^2$ via cyclic Jacobi ($\le 12$ sweeps) + 32-step PSD bisection.
2. **Rolling Resistance:** Sphere and curved-cylinder side manifolds append one non-warm-started rolling row bounded by $C_{rr}\,r\sum\lambda_N$.
3. **Feature Warm-Starting (`ContactFeatureSetKey`):** Warm-starts only when sorted complete feature/patch membership matches the prior substep.
4. **Supported-Impact Restitution:** Groups bouncing contacts ($v_n > \max(\text{threshold}_A, \text{threshold}_B)$) with active supporting contacts (`ExpandRestitutionSupports`) and guide-linked bodies, applying accumulated active-set block targets (`-e * approach`, `0` support), one post-bounce friction/rolling pass, and per-group kinetic-energy cap $\le \max(E_{\text{relaxed}}, E_{\text{pre-solve}})$.

<a id="8-demand-grown-reusable-scratch-and-scene-buffers"></a>
### 5.7 Demand-Grown Zero-Allocation Buffers
Scratch spans (`Scratch<T>`), BVH nodes (`64`), pose slots (`16`), event slots (`32`), and animation pools (`16`/`8`) grow geometrically at `75%` watermarks from actual demand (never worst-case Cartesian reservations), committing replacement buffers atomically prior to epoch swaps (`ENGINE-TICK-ALLOCATION`, `ENGINE-CAPABILITY-INSTANCES`).

---

<a id="capability-inventory"></a>
## 6. Generic Capability Inventory

Every element instantiates subsets of these shared capabilities purely from declaration data:

| Capability | Declared Data | Shared Execution Kernel |
| :--- | :--- | :--- |
| **Rigid Body** | Mass, COM, principal frame & inertia, pose, velocity, `LinearDrag`, `MotionKind` (`Static`/`Dynamic`) | 480 Hz Symplectic Euler, exact exponential drag, tick-local quaternions |
| **Colliders & Shapes** | `Sphere`, `Box`, `Plane`, `Cylinder`, hollow `Tube`/`Frustum`/`Torus` (`Profile` target), `CollisionParticipation` / `TargetSelector` | Closed-form analytic/SAT manifolds + exact hollow SDFs; invalid kinds reject atomically |
| **Materials** | `Restitution`, `BounceThreshold`, `StaticFriction`, `DynamicFriction`, `RollingResistance` | Geometric-mean friction, product restitution, max threshold, rolling row |
| **Constraints & Drives** | `Prismatic` (8 rows + servo), `Revolute` (10 rows + stop/friction/drive), `MechanicalTransmission`, `TensileSpan`, `DrivenSurface`, `CompliantSurface` | Shared TGS Soft solver + reciprocal belt surface coupling |
| **Force Regions** | Gravity, `PlanarGuide` (`<= 12 m/s²`), conical airflow, pressure-scaled ambient loads (box/cyl regions `ENGINE-FIELD-FORCE`, buoyancy `ENGINE-LIQUID`) | Pre-integration force accumulation (`<= 64 m/s²` body bound; directly authored acceleration fields `<= 16 m/s²`) |
| **Sensors & Triggers** | `ResidenceSensor`, `AperturePassage`, `ContactLoadSensor`, `OrientationSensor`, `ContactTrigger`, gauges, `TargetSelector` | Substep-endpoint / tick predicates → `WorkshopRead` & SPMC `EventRing` |
| **Finite Stores & Networks** | `ElectricalSource`, `ContactWork`, `SealedGas`, thermal/fluid/optical/acoustic/radiation nodes, package-local ports | Staged domain solvers & conservative bulk/remainder settlement |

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
| **Tunneling** | Spheres via conservative advancement; general $\ge 1\text{ cm}$ barriers (`ENGINE-TUNNEL-QUALIFICATION`) | 480 Hz substeps + velocity-expanded speculative contacts |
| **Energy Conservation** | $\Delta K_{\text{system}} \le E_{\text{store}}$ (`StorePayment`/`SourcePayment`); restitution $\le \max(E_{\text{relaxed}}, E_{\text{pre-solve}})$; slop gain $\le \sum mgs_{\text{slop}}$ | Proportional power scaling + restitution group cap |
| **Crossing & Hollow Bounds** | Substep crossing precision (`ENGINE-SENSOR-VOLUMES`); near-origin SDF $\le 10^{-5}\text{ m}$; mesh vs SDF $\le 5\text{ mm}$ | `HollowSolid` / `RemoveInternalHollowEdges` |

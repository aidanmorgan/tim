# High-Performance WASM SIMD Physics Core & Memory Layout

This document defines the **parallel, data-oriented WASM SIMD128 IEEE-754 `f32` physics engine** for Curious Contraptions. It simulates concurrent multi-domain bodies with zero steady-state allocations at fixed **480 Hz** substeps ($h = 1/480\text{ s}$; `8`, **4**, or `2` substeps per `60` / **120** default / `240 Hz` committed tick).

> **Progressive Disclosure Guide:**
> - **Level 1 (§1–§2):** Web Worker concurrency, Tri-Graph boundaries, data-oriented SoA/SIMD design, and single-mechanism invariants.
> - **Level 2 (§3):** Canonical `f32` precision, Compiled World ABI (`PhysicsGpuAbi` `224 B` header / `PhysicsWorldLayout` 21 tables), worker execution arrays, and wire/ring distinction.
> - **Level 3 (§4–§5):** Staged tick pipeline (`combined tick order`) and core parallel/SIMD physics algorithms (`Quad-BVH`, `DSU` islands, TGS Soft, central friction, restitution).
> - **Level 4 (§6–§7):** Generic Capability Inventory and Game-Grade Numerical Envelope.

Under [Architecture & Isolation](architecture-and-isolation.md), zero external physics libraries, zero element-specific branches, and zero duplicate mechanisms for the same outcome exist. *(Open `ENGINE-*` completion targets are tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status).)*

---

## 1. Platform Authority & Lock-Free Worker Concurrency

- **Dedicated Simulation Worker (`CuriousContraptions.Simulation`):** All physics, broadphase, narrowphase, constraints, multi-domain networks, and discrete controllers execute in compiled C# Full-AOT WebAssembly with 128-bit SIMD (`wasm-simd128`) on its own OS worker thread (`CuriousContraptions.Simulation/wwwroot/worker.ts`, shipped as `worker.js`, owns only runtime bootstrap and byte transport).
- **Parallel Execution Model:** Simulation executes concurrently with `clock-master.js` (lock-free clock probes), the 60 Hz `Animation.Worker` (cosmetic evaluators), and the main-thread WebGL 2 / target WebGPU instanced renderer (`ENGINE-INSTANCED-RENDERING`). Data flows strictly one-way via lock-free `SharedArrayBuffer` rings (`WorkshopPoseRing`, `EventRing`, `WorkshopClockRing`) with zero synchronous GPU readbacks (`mapAsync`) and no compute-shader dependencies.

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
|               2. PHYSICS GRAPH (WASM SIMD128 Execution Core)                  |
|  Compiled World ABI (224 B Header + 21 Tables) -> Aligned f32x4 SoA Arrays    |
|  Dynamic Quad-BVH (4-child SIMD) | DSU Islands & Sleep | TGS Soft 480 Hz      |
+---------------------------------------+---------------------------------------+
                                        | SharedArrayBuffer PoseRing & EventRing
                                        v
+-------------------------------------------------------------------------------+
|               3. RENDERING GRAPH (Main Thread + 60 Hz Animation Worker)       |
|  Sole-writer bindings -> Display interpolation -> WebGL 2 / WebGPU Instancing |
+-------------------------------------------------------------------------------+
```

### Parallel & Vector Data Principles (`f32x4` SoA & Island Parallelism)
1. **SIMD Vectorization (`Vector128<float>` / `f32x4`):**
   - Already active in 4-row constraint/allocation kernels (`SoftConstraint.Solve4`, `PrismaticConstraintSolver`, `RevoluteConstraintSolver`, `TensileConstraintSolver`, `ContactWorkImpulse`, `ProportionalAllocation`).
   - Target SoA layout (`ENGINE-SOA-SIMD`, expanding worker-local unpacking into 64-byte aligned parallel arrays): `posX/Y/Z + invMass`, `rotX/Y/Z/W`, `velX/Y/Z + linearDrag`, `angVelX/Y/Z + flags`, 4-child transposed `Quad-BVH` node bounds, and 4-point contact manifold lanes evaluated directly across 128-bit `f32x4` registers.
2. **Disjoint Island Parallelism (`ENGINE-ISLANDS-SLEEP`, `ENGINE-PARALLEL-ISLANDS`):**
   - Union-Find (`DSU`) with path compression partitions dynamic bodies linked by active contacts, joints, transmissions, and tensile spans into independent islands while leaving static anchors (`RigidMotionKind.Static`) unmerged.
   - Each island owns disjoint mutable body/constraint slice indices, enabling lock-free parallel island solve/relax without cross-thread atomics.
3. **Cache-Locality & Zero Steady-State Allocation (`ENGINE-TICK-ALLOCATION`):**
   - Hot worker loops execute over reusable contiguous value arrays and demand-grown spans (`WorkshopPhysicsEngine.Scratch<T>`), guaranteeing zero GC heap allocations per tick at stable topology.

### Single-Mechanism Rule (No Dual Paths)
- **Linear & rotary actuation:** Exclusively TGS Soft `Prismatic` (8 rows) & `Revolute` (10 rows) joint drives ([Constraints & Drives](constraints-drives-and-transmissions.md))—never direct velocity overwrites or teleportation.
- **Belt surfaces:** Exclusively `DrivenSurface` reading a bound `Revolute` shaft (`g * qdot * direction`)—never a second surface velocity motor.
- **Spatial guidance vs Deformable beds:** Spatial fields use `PlanarGuide` / domain force regions; deformable elastic beds use `CompliantSurface`.
- **Real-time poses vs Step telemetry:** Smooth display interpolation reads lock-free `WorkshopPoseRing` slots (`PoseReader` direct wiring under `ENGINE-WIRE-ABI`); `PhysicsBodyWire` (`96 B`) / `PhysicsMotionRead` (`80 B` substep pieces) supply committed read/trace inspection in `WorkshopRead`.

<a id="zero-element-assumptions-physics"></a>
### Zero Element Assumptions & Forward-Only Deletion
Nothing inside compilation or physics kernels branches on element identity, infers hinges from body ordinals, picks first-matching drives/surfaces, or retains superseded schemas or compatibility paths. See [Architecture & Isolation](architecture-and-isolation.md#current-status).

---

<a id="numeric-representation"></a>
<a id="numeric-representation-and-precision"></a>
## 3. Numeric Representation, World ABI & Worker Memory

All authoritative coordinates, velocities, parameters, and impulses use **IEEE-754 single-precision floating-point (`f32`)**.

### 3.1 Canonical Precision Rules
- **Arithmetic:** `f32` (24-bit mantissa, $\approx 7.2$ decimal digits) matching WASM `f32x4`. Gravity $= 9.81\text{ m/s}^2$; principal inertia admitted in $[2^{-32}, 2^{19})\text{ kg}\cdot\text{m}^2$ within $6\cdot 2^{-24}$ relative tolerance.
- **Time (`PhysicalTime`):** `u64` 480 Hz ordinal plus bounded `f32` phase in $[-2048, 2048)$ (`4096` units/ordinal; ordinal `0` non-negative phase). External clocks subtract signed `I64` nanoseconds before scaling.
- **Spatial Precision (`CellOrigin` + `LocalPosition`):** Construction coordinates pair `CellScale.Metres = -4` (`CellOrigin I32×3` in $[-1024, 1024]$, $1\text{ cell} = 1/16\text{ m}$) with `LocalPosition f32×3` in $[-0.5, 0.5)$, decoding to world metres via $\mathbf{p} = (\mathbf{Cell} + \mathbf{Local}) / 16.0 \in [-64, +64]\text{ m}$.
- **Velocity Bounds:** Clamped **twice per substep** (after Solve integration and after Relax + Restitution) to $(1 - 2^{-20}) \times 64\text{ m/s}$ linear and $(1 - 2^{-20}) \times 128\text{ rad/s}$ angular (`SpeedClamp`, `SpinClamp`) so `f32` squared norms remain finite and non-overflowing.

<a id="precision-status"></a>
### 3.2 Compiled World ABI (`PhysicsGpuAbi` & `PhysicsWorldLayout`)
Every compiled world carries **zero version fields** and exact dynamic counts (`PhysicsWorldLayout` derives all table byte offsets deterministically from the **224-byte Header** in exact sequential order). Structural validation rejects mismatched byte counts, nonzero reserved padding, undefined enums, or non-finite values atomically:

| Order & Table | Width | Canonical Contiguous Layout (`PhysicsGpuAbi*.cs` / `PhysicsWorldLayout.cs`) |
| :--- | :--- | :--- |
| **0. World Header** | `224 B` | `Reserved=0` (+0), `Status` (+4), `Failure` (+8), core counts (+12..28), `Epoch` (+32), `Tick` (+40), `Cadence` (+48), `PhysicalProfile` (+52), `Revision` (+56), `DocumentLow/High` (+64..79), `NextIdentity` (+80), `SourceOrdinal` (+88), `CapturedCount` (+92), capability counts (+96..152, `pad=0` +156), `PhysicalRevision` (+160), domain/gas/airflow counts (+168..208), `pad=0` (+212..223) |
| **1. `Body`** | `160 B` | `Identity U64` (+0), `MotionKind U32` (+8), `Cell I32×3` (+16), `Local f32×3` (+32), `Rotation f32×4` (+48), `Velocity f32×3` (+64), `AngularVelocity f32×3` (+76), `Mass f32` (+88), `LinearDrag f32` (+92), `Gravity f32×3` (+96), `CentreOfMass f32×3` (+108), `PrincipalFrame f32×4` (+120), `PrincipalInertia f32×3` (+136), `PayloadPolicy U32` (+148), `pad=0` (+152..159) |
| **2. `Material`** | `32 B` | `Identity U64` (+0), `Restitution` (+8), `BounceThreshold` (+12), `Friction` (+16), `RollingResistance` (+20), `pad=0` (+24..31) |
| **3–7. Sensors & Guides** | `96 B` / `64 B` | `ResidenceSensor` (`96 B`, `88 B` decl), `PlanarGuide` (`96 B`), `Trigger` (`64 B`), `ContactWork` (`64 B`, `36 B` decl), `OrientationSensor` (`64 B`, `40 B` decl, ref quat +16) |
| **8. `Motion`** | `16 B + 640 B × Dynamic` | `PhysicsMotionRead`: `16 B` header + `8` substep `80 B` polynomial pieces per dynamic body |
| **9–10. Electrical** | `64 B` / `16 B` | `ElectricalSource` (`64 B`, `32 B` decl, `f32` bulk/remainder +44..59), `ElectricalBinding` (`16 B`: source slot → energy store slot) |
| **11–18. Constraints, Surfaces & Work** | `224 B` / `64 B` / `112 B` / `176 B` / `32 B` / `208 B` / `80 B` / `128 B` | `Prismatic` (`224 B`, 8 rows + `20 B` drive), `ContactLoadSensor` (`64 B`), `TensileSpan` (`112 B`), `Revolute` (`176 B`, 10 rows + `8 B` drive), `CompliantSurface` (`64 B`), `CompliantEngagement` (`32 B`, dense baseline → sparse `ENGINE-CAPABILITY-INSTANCES`), `MechanicalTransmission` (`208 B`), `EnergyStore` (`80 B`), `ChamberRegion` (`128 B`), `FiniteWorkActuator` (`64 B`) |
| **19–20. Gas, Inventory & Airflow** | `128 B` / `16 B` / `32 B` / `64 B` / `144 B` | `GasStore` (`128 B`), `GasShape` (`16 B`), `InventoryMass` (`16 B`), `AmbientLoad` (`32 B`), `IntegrityObserver` (`64 B`), `CoordinateTravelObserver` (`32 B`), `AirflowSource` (`144 B`), `AirflowReceiver` (`32 B`), `RotaryAirflowCapture` (`64 B`), `AirflowSample` (`16 B`), `AirflowExclusion` (`16 B`) |
| **21. `Collider`** | `96 B` | `Identity U64` (+0), `BodySlot U32` (+8), shape discriminant (`Sphere`, `Box`, `Plane`, `Cylinder`, hollow `Tube`/`Frustum`/`Torus`), material slot, local pose, extents/SDF parameters, extrusion clipping / `TargetSelector` |

### 3.3 Worker Execution Storage vs Pose Ring & Telemetry
- **Worker Solver Arrays:** Admission unpacks ABI tables into contiguous worker solver storage (`WorkshopDynamicBvh`, contact manifolds, constraints, `Scratch<T>` pools; converging to flat `f32x4` SoA arrays under `ENGINE-SOA-SIMD` and Dual Quad-BVH under `ENGINE-SPATIAL-QUERIES`).
- **Pose Ring (`WorkshopPoseRing`):** Lock-free `SharedArrayBuffer` (`16 B` header + `capacity × 64 B PoseRingBody`: `px/py/pz`, `qx/qy/qz/qw`, `vx/vy/vz`, `flags`, `GpuBodyId` at `+48`; `3` bootstrap slots scaling to derived multi-buffer depth read directly by renderer under `ENGINE-WIRE-ABI` / `ENGINE-WASM-THREADS`).
- **Snapshot & Step Trace (`WorkshopRead`):** `PhysicsBodyWire` (`96 B`: `Id +0`, `Cell +8`, `Local +20`, `Rotation +32`, `CoM +48`, `Vel +60`, `AngVel +72`), `PhysicsMotionRead` (`80 B` pieces), and `PhysicsCaptureRead` (`32 B`) deliver committed read/replay inspection.

---

<a id="solver-model"></a>
<a id="solver-model-and-scalable-mechanics"></a>
## 4. Single-Tick Solver Pipeline (`480 Hz` Substeps)

The canonical cross-domain execution schedule obeys [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order); inside mechanical execution:

```text
  [Tick Start: Signal DAG + Supply Prep -> Acoustic Emission / Occurrences (tick n-1 poses)]
                 |
                 v
  [8, 4, or 2 × 480 Hz Mechanical Substeps (h = 1/480 s; 60 / 120 / 240 Hz commits)]
     1. Gas step -> Liquid step -> Supply Grants (substeps allocate dt/N shares)
     2. Continuous-work trials, guides, membranes, gravity & exact exp(-c*h) drag, motor replays
     3. BVH broadphase + Analytic / Hollow SDF narrowphase + 4-Pt reduction + Speculative CCD
     4. DSU Islands & Sleeping (ENGINE-ISLANDS-SLEEP) + Warm-Start (FeatureSetKey)
     5. Box2D v3 TGS Soft Solve + Central Friction Patches + Rolling Resistance -> Integrate & Clamp
     6. Unbiased Relax Sweeps (Normals rigid; Declared Springs active)
     7. Supported-Impact Restitution Block Solve + Group Energy Cap + Second Velocity Clamp
     8. Substep commits: constraints, travel, contact loads, integrity, contact obs, motion pieces
                 |
                 v
  [Post-Substep: Optical Ray & Ionizing Radiation Solve -> Thermal Exchange & Phase -> Commit]
     Reads final tick-n poses & grants -> Thermal conduction/reactions -> Sensors, EventRing & WorkshopRead
```

*(Non-mechanical domain laws live in [Multi-Domain Simulation](multi-domain-simulation.md); discrete controllers and Event Ring publication in [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md).)*

---

<a id="modern-engine-patterns"></a>
## 5. Core In-Engine Physics Patterns & Algorithms

### 5.1 Dynamic AABB BVH Broadphase (`WorkshopDynamicBvh`)
1. **Dual-Tree & Velocity Fattening:** Static geometry occupies a cold static BVH (`±100 m` static plane bounds oriented along plane normal); dynamic bodies occupy a separate dynamic tree fattened by substep displacement/spin:
   $$\mathbf{AABB}_{\text{fat}} = \left[ \mathbf{p}_{\min} - (|\mathbf{v}|h + s_{\text{slop}}), \; \mathbf{p}_{\max} + (|\mathbf{v}|h + s_{\text{slop}}) \right]$$
   Dynamic nodes skip refitting whenever moving colliders remain inside their fattened box (`ENGINE-SPATIAL-QUERIES`).
2. **Transposed 4-Child SIMD Quad-BVH (`ENGINE-SPATIAL-QUERIES` / `ENGINE-SOA-SIMD`):** Inner nodes pack 4 child AABBs into transposed `f32x4` vectors ($\mathbf{min}_x, \mathbf{max}_x, \mathbf{min}_y, \mathbf{max}_y, \mathbf{min}_z, \mathbf{max}_z$), testing all 4 children concurrently with `f32x4` bounds comparisons and `i32x4.bitmask` ($O(\log_4 N)$ traversal), serving both pair overlaps and ordered crossing segment casts (`Airflow`, `Optical`, `Acoustic`, `Radiation`).

### 5.2 Analytic & Hollow SDF Narrowphase + Speculative CCD
1. **Closed-Form Primitives:** `Sphere–Sphere/Box/Plane`, `Box–Plane/Box` (15-axis SAT + reference-face clipping), and solid `Cylinder` (`local +Y` support $h|\mathbf{u}\cdot\mathbf{a}| + r\sqrt{1 - (\mathbf{u}\cdot\mathbf{a})^2}$, axial $mr^2/2$ and transverse $m(3r^2 + w^2)/12$ inertia, 4-point cap manifolds for $|\mathbf{n}\cdot\mathbf{a}| \ge 0.98$, generator stretches, fixed `SegmentSteps = 24`, `RimSamples = 16`, `RimSteps = 16`) execute via shape-pair dispatch. (`Capsule` and `Hull` proxies refuse at bundle time; extruded convex profiles belong to `ENGINE-PROFILE-COLLIDER`.)
2. **Exact Hollow SDFs:** `Tube`, `Frustum`, and `Torus` (static and dynamic) execute through [Hollow SDF Geometry](hollow-sdf-geometry.md) (`HollowSolid`, `HollowContactQuery`, and `RemoveInternalHollowEdges`).
3. **4-Point Manifold Reduction:** Patches reduce deterministically per normal block to: (1) deepest point, (2) farthest from #1, (3) max triangle area, (4) max quad area/span (compound bodies retain independent 4-point blocks).
4. **Speculative CCD:** Pairs within $0.004\text{ m} + (|\Delta\mathbf{v}| + \text{spin reach})h$ allocate speculative constraints targeting $-g/h$. Spheres closing within two substeps run conservative advancement ($\le 4$ probes; non-sphere CCD qualification belongs to `ENGINE-TUNNEL-QUALIFICATION`).

### 5.3 DSU Islands, Sleeping & Canonical Ordering (`ENGINE-ISLANDS-SLEEP` / `ENGINE-SPATIAL-QUERIES`)
- Union-Find (`DSU`) with path compression partitions dynamic bodies connected by active contacts, joints, transmissions, and tensile spans into independent islands while leaving static bodies unmerged.
- **Sleeping State Machine:** Islands with $\|\mathbf{v}\| < 0.01\text{ m/s}$ and $\|\boldsymbol{\omega}\| < 0.02\text{ rad/s}$ for $> 0.5\text{ s}$ sleep cleanly while **non-mechanical timers, residence/aperture sensors, triggers, and stores stay active**.
- **Canonical Ordering:** Sort candidate pairs strictly by $(\min(A, B), \max(A, B), \text{FeatureId})$ so solver accumulation remains deterministic and independent of tree traversal order.

### 5.4 Symplectic Euler Integration & Principal-Frame Inertia
- **Symplectic Update (480 Hz):** $\mathbf{v}_{t+h} = \mathbf{v}_t + \mathbf{M}^{-1}\mathbf{F}_{\text{ext}}h + \mathbf{M}^{-1}\mathbf{J}^T\boldsymbol{\lambda}$, $\mathbf{x}_{t+h} = \mathbf{x}_t + \mathbf{v}_{t+h}h$.
- **Exact Exponential Drag:** $\mathbf{v} \leftarrow \mathbf{v}\,e^{-c\,\Delta t}$ after gravity each substep (plus optional pressure-scaled ambient loads).
- **Principal-Frame Inertia Factorization & Exact Quaternions:** Inverse inertia acts along world principal axes; tick-local relative quaternions integrate exact small-angle rotations ($\Delta\mathbf{q}\,\mathbf{q}_{\text{rel}}$, $\mathbf{q} = \text{Normalize}(\mathbf{q}_{\text{rel}}\,\mathbf{q}_{\text{start}})$ via `Quaternion.Normalize`).

<a id="6-unified-compliant-soft-constraints-spring-damper-formulation"></a>
### 5.5 TGS Soft Constraints, Normal Slop Band & Solve/Relax Rules
$$\beta = \frac{h\omega}{2\zeta + h\omega}, \qquad \gamma = \frac{1}{h\,m_{\text{eff}}(2\zeta\omega + h\omega^2)}, \qquad \mathbf{M}_{\text{eff}} = \left(\mathbf{J}\mathbf{M}^{-1}\mathbf{J}^T + \gamma\right)^{-1}$$
$$\Delta\boldsymbol{\lambda} = -\mathbf{M}_{\text{eff}}\left(\mathbf{J}\mathbf{v} + \frac{\beta}{h}C + \gamma\boldsymbol{\lambda}_{\text{total}}\right)$$
- **Solve vs Relax:** Stabilisation softness ($60\text{ Hz}, \zeta = 10$ on contacts and ropes) applies **only in Solve**, running rigid unbiased ($\gamma = 0, \beta = 0$) in **Relax** so compliance sag never creates false travel/work on joints or ropes. Declared springs (`Prismatic.Spring`, `Revolute.Axial`) keep softness active in both passes.
- **`NormalBranch` Slop Band:** For $s = \text{separation} + 0.2\text{ mm}$, solve rigidly when $s > 0$ outside soft manifolds, or soft with $-0.012\text{ m/s}$ recovery cap inside, eliminating rigid-ledge walking.
- **Equilibrated Active-Set Solver:** Pivot threshold $64\cdot 2^{-24}$, residual tolerance $64\cdot 2^{-24}\max(s_{\text{slop}}/h, |b|_{\max}, \|\mathbf{K}\mathbf{z}\|_\infty)$.

### 5.6 Central Friction, Rolling Resistance & Supported-Impact Restitution
1. **Central Friction Patches (`ContactFeatureIdentity`):** Co-planar contacts on the same pair ($\le 128\,\text{ulp}$ normal agreement, $\text{span}\cdot\|\Delta\mathbf{n}\| \le s_{\text{slop}}$) share one centroid + RMS tangent radius $r$, solving two tangents + twist $r\omega_{\text{rel}}$ inside $\lambda_1^2 + \lambda_2^2 + \lambda_3^2 \le (\mu N)^2$ via cyclic Jacobi ($\le 12$ sweeps) + 32-step PSD bisection.
2. **Rolling Resistance:** Sphere and curved-cylinder side manifolds append one non-warm-started rolling row bounded by $C_{rr}\,r\sum\lambda_N$.
3. **Feature Warm-Starting (`ContactFeatureSetKey`):** Warm-starts only when sorted complete feature/patch membership matches the prior substep.
4. **Supported-Impact Restitution:** Groups bouncing contacts ($v_n > \max(\text{threshold}_A, \text{threshold}_B)$) with active supporting contacts (`ExpandRestitutionSupports`) and guide-linked bodies, applying accumulated active-set block targets (`-e * approach`, `0` support), one post-bounce friction/rolling pass, and per-group kinetic-energy cap $\le \max(E_{\text{relaxed}}, E_{\text{pre-solve}})$.

<a id="8-demand-grown-reusable-scratch-and-scene-buffers"></a>
### 5.7 Demand-Grown Zero-Allocation Buffers
Scratch spans (`Scratch<T>`), BVH nodes, pose slots (`16` default), event slots (`32` default), and animation pools (`12`/`16` default) grow geometrically at `75%` watermarks from actual demand (never worst-case Cartesian reservations), committing replacement buffers atomically prior to epoch swaps (`ENGINE-TICK-ALLOCATION`, `ENGINE-CAPABILITY-INSTANCES`).

---

<a id="capability-inventory"></a>
## 6. Generic Capability Inventory

Every element instantiates subsets of these shared capabilities purely from declaration data:

| Capability | Declared Data | Shared Execution Kernel |
| :--- | :--- | :--- |
| **Rigid Body** | Mass, COM, principal frame & inertia, pose, velocity, `LinearDrag`, `MotionKind` (`Static`/`Dynamic`) | 480 Hz Symplectic Euler, exact exponential drag, tick-local quaternions |
| **Colliders & Shapes** | `Sphere`, `Box`, `Plane`, `Cylinder`, hollow `Tube`/`Frustum`/`Torus` (`Profile` target), `CollisionParticipation` / `TargetSelector` | Closed-form analytic/SAT manifolds + exact hollow SDFs; invalid kinds reject atomically |
| **Materials** | `Restitution`, `BounceThreshold`, `Friction`, `RollingResistance` | Geometric-mean friction, product restitution, max threshold, rolling row |
| **Constraints & Drives** | `Prismatic` (`224 B`, 8 rows + servo), `Revolute` (`176 B`, 10 rows + stop/friction/drive), `MechanicalTransmission` (`208 B`), `TensileSpan` (`112 B`), `DrivenSurface`, `CompliantSurface` (`64 B`) | Shared TGS Soft solver + reciprocal belt surface coupling |
| **Force Regions** | Gravity, `PlanarGuide` (`<= 12 m/s²`), conical airflow, pressure-scaled ambient loads (`AmbientLoad`, `ENGINE-FIELD-FORCE`, `ENGINE-LIQUID` buoyancy) | Pre-integration force accumulation (`<= 64 m/s²` body bound; directly authored acceleration fields `<= 16 m/s²`) |
| **Sensors & Triggers** | `ResidenceSensor`, `AperturePassage`, `ContactLoadSensor`, `OrientationSensor`, `Trigger`, `IntegrityObserver`, `CoordinateTravel`, gauges, `TargetSelector` | Substep-endpoint / tick predicates → `WorkshopRead` & SPMC `EventRing` |
| **Finite Stores & Networks** | `ElectricalSource`, `EnergyStore`, `ContactWork`, `GasStore`, `ChamberRegion`, thermal/fluid/optical/acoustic/radiation nodes, package-local ports | Staged domain solvers & conservative bulk/remainder settlement |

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

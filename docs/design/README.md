# Curious Contraptions — Design Documentation Index

This directory (`docs/design/`) is the **single authoritative home for all system, game, physics, animation, rendering, and visual design documentation**. Every core concept has **one document** and **one canonical mechanism**, designed for parallel multi-worker execution over shared WebAssembly memory (`WasmEnableThreads` + `wasm-simd128`), schema-generated wire boundaries, GPU-instanced rendering, and element-free data-driven extensibility.

> **How to Navigate (Progressive Disclosure):**
> 1. Start with **Tier 0** to grasp the Tri-Graph architecture, thread/worker boundaries, and one-way-per-concept rules.
> 2. Read the single **Tier 1–3** document owning the subsystem you are implementing or reviewing.
> 3. Consult **Tier 4** (`visual-and-ux-design` and performance budgets) for visual styling and release qualification bounds.

---

## Tier 0 — System Spine, Isolation & Authoring Foundation

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **1** | [Architecture & Package Isolation](architecture-and-isolation.md) | Tri-Graph parallel workers (`Main` / `Simulation` with WASM Threads / `Clock Master` / `Animation` / `Audio`), Balanced Coupling (`coupling.dev`), `elements/<Name>/` isolation invariants, the engine layer model (L0–L8, step scheduler S, acyclic seam contracts), one-way unilateral commit (`ENGINE-ONE-WAY-INSTALL`), command/query vs SPMC `EventRing`, forward-only deletion rules, and open engine tracking (`#current-status`) |
| **2** | [Element Packages, Scenes & Bundles](element-packages-and-bundles.md) | `IPuzzleElementDeclaration`, `.tscn` visual/proxy/locator (`Loc_Port_<Id>` / `SocketWorld`, `Loc_Socket_<Id>`, `Loc_Immersed_<Id>`) anatomy, `tools/BundleElements`, `PartRegistry.Load()`, strongly typed `PartId` & package-local `PortId`, list-valued sparse capabilities & `Choice`/parameter bindings, solid connection materials, `TargetMask`, and multi-domain port compatibility |
| **3** | [Scene Graph & Run Compilation](scene-graph-and-compilation.md) | Main-thread Logical Machine Graph (`WorkshopGenericInstance`, `MachinePart`, `WorkshopConnections`), `CellScale = 2^-4 m` (`(Cell + Local) / 16`) & body `Owner`, player `mount`/`point` assembly joints, configurable Run length (`<= 300 s`), multi-condition `WorkshopGoalEvaluator`, version-free single-schema FlatBuffers saves (`schemas/workshop_wire.fbs`), and 6-step atomic Compile-at-Run transaction |

## Tier 1 — High-Performance Parallel Physics Engine (`WASM SIMD128`, 480 Hz Substeps)

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **4** | [Physics Core & SoA Execution](physics-core-and-soa.md) | 64-byte-aligned columnar Structure-of-Arrays (SoA) tables in WASM Threads shared memory (`ENGINE-SOA-SIMD`), zero-copy derived-depth `WorkshopPoseRing`, `60/120/240 Hz` ticks (`8/4/2 × 480 Hz` substeps) in the one tick order of §4 by engine layer, Dual Persistent 4-wide SIMD Quad-BVH & batched spatial queries, analytic narrowphase + extruded convex profiles, DSU parallel islands & sleeping, Symplectic Euler with Euler's gyroscopic term, the one `Row` table with per-row softness and warm keys, the kernel contract (`Solve(view, pass)`) over Push, Relax, PostBounce and Kick passes, budgeted drives as bounded rows, central friction patches in Relax, the restitution pass with a start-state energy cap, demand-grown watermark buffers, the gameplay-derived Game-Grade Numerical Envelope with its accurate load ratio, and the Solver Annex |
| **5** | [Hollow SDF Geometry](hollow-sdf-geometry.md) | Analytic revolved-meridian SDFs (`Tube`, `Frustum`, `Torus`) on static & dynamic bodies, `.tscn` hollow proxy rules, `HollowSolid` / `HollowContactQuery`, seam pruning (`RemoveInternalHollowEdges`), and `5 mm` mesh-to-SDF bound |
| **6** | [Constraints, Drives & Transmissions](constraints-drives-and-transmissions.md) | Actuation and compliance as rows of the one `Row` table: `Prismatic`, `Revolute`, `Fixed`/`Spherical` joints naming both bodies, coordinate holds & release, bounded drive rows, `MechanicalTransmission` & force-bounded/toothed `ConnectionMaterial` links, `TensileSpan` dynamic guides/winding/cutting, `DrivenSurface`, `CompliantSurface` rows from sparse engagement with friction, player assembly joints, and load-limited `ENGINE-FRACTURE` fragment substitution at the next substep boundary |
| **7** | [Multi-Domain Simulation & Conservation](multi-domain-simulation.md) | Single canonical solver & cross-domain exchange accounting (`StorePayment`/`SourcePayment` conservative `f32` bulk/remainder pairs, `dt`-scaled proportional grants) for `Electrical` reachability, `FieldForce`, conserved `Fluid`/`Gas`/`Airflow` (reaction + angular drag)/`Liquid`/`Granular`, `Optical` spectral rays, `Acoustic` waves, `Thermal`/Phase/Burn/Blast, Grouped Ionizing `Radiation`, and `SurfaceState` treatments |

## Tier 2 — Discrete Logic, Events, Worker Protocol & Time

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **8** | [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md) | Indexed arbitrary-pair contact observations (`ContactTrigger`, `ContactWork`, `ContactLoad`, `IntegrityObserver`, begin/end touch), in-tick shape-based frame-relative sensors (`Residence`, `AperturePassage`, `OrientationTilt`), independent signal owners & composable N-input `SignalNodeId`s (threshold, edge, saturating count, monotone self-edge cycle rule, rearming/zero timers, Reset-dominant latch), and lock-free SPMC `SharedArrayBuffer` `EventRing` |
| **9** | [Worker Transport, Clocks & Lifecycle](worker-transport-and-lifecycle.md) | Host lifecycle (`Building`/`Running`/`Paused`/`Completed`/`Faulted`), `WorkshopCommandRouter` & `ConfigureRunControl`, `M01`–`M28` atomic transactions, unilateral one-way install (`ENGINE-ONE-WAY-INSTALL`), single-schema FlatBuffers (`schemas/workshop_wire.fbs`) + C#-to-TS enum generation (zero hand byte offsets), demand-grown leases/credits, `WorkshopTickLoop`, `clock-master.js`, `PhysicalTime`, exact `nq/p` rational pulses, derived-depth `WorkshopPoseRing` & `WorkshopClockRing` |

## Tier 3 — Parallel Animation & Universal Instanced GPU Rendering

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **10** | [Animation Engine & Instanced Rendering](animation-and-rendering.md) | Strictly disjoint 3-channel display model enforcing sole property writers: zero-copy `WorkshopPoseRing` + `SocketWorld`, stateless `WorkshopRead` direct properties, and 60 Hz `AnimationWorker` (`BindingDescriptorId` `SHA256` sealed kinds `1–9`, `FeedbackKind 1–12`, `AnimationBatch` evaluators, `UniformScale` → `ScaleX/Y/Z`, acoustic `Wavefront` present-once lifecycle, monotonic `AnimationInstanceId` incarnation, single batched per-pulse output table) driving universal WebGL 2 (`drawElementsInstanced`) / WebGPU (`drawIndexed`) GPU instanced batches (`ENGINE-INSTANCED-RENDERING`) |

## Tier 4 — Gameplay Tuning, Performance Budgets & Visual Direction

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **11** | [Difficulty & Bounded Assistance](difficulty-and-assistance.md) | Compile-time `Forgiving`/`Balanced`/`Precise` profiles, Run-start quintic placement blend (`6t⁵−15t⁴+10t³`), and declared `ForceRegion` / `PlanarGuide` receiver guides |
| **12** | [Performance & Release Qualification](performance-and-qualification.md) | Parallel worker/GPU frame budgets (`p95 <= 2.5 ms` physics, `<= 2 ms` animation, `<= 1 ms` bridge, `30–144 Hz` pacing), zero steady-state allocations, instancing cost controls, and hardware scenario matrix |
| **13** | [Visual & UX Design Direction](visual-and-ux-design.md) | Monument Valley-inspired colour system, typography, sculptural forms, contextual gizmos & dashed projections, connection marks, mechanism cue behaviors, optical beam palette, and preservation checklist |
| **14** | [Player Experience: Connecting Parts](player-experience.md) | Sockets as points on the bench, drawing and changing strands, plain reasons for refusals, missing connections, ropes over pulleys, first help and keyboard; what the engine must supply for them |

---

## One-Way-Per-Concept Rule (Architectural Canon)

No subsystem may introduce a second pathway to achieve any of the following outcomes:

| Concept | The One Canonical Mechanism | Explicitly Forbidden Alternatives |
| :--- | :--- | :--- |
| **Element Definition & Loading** | `elements/<Name>/` (`IPuzzleElementDeclaration` + `.tscn`) → `tools/BundleElements` → `elements/elements.bundle.json` → `PartRegistry.Load()` | Closed part enums, procedural C# mesh builders, runtime `.tscn` socket searches, second catalogues |
| **Boundary Layouts & Enums** | Single FlatBuffers schema `schemas/workshop_wire.fbs` (`flatc` 25.2.10 C#/TS `struct`s/`table`s + wire enums) + C#-to-TS generator for non-wire C# enums | Hand-coded C#/TS byte offsets, vtable literals, opaque byte blobs (`motion: [uint8]`), hand-mirrored TS enums |
| **State Mutation & In-Run Tuning** | Sequenced commands via `WorkshopCommandRouter`; run-time edits via `ParameterRunEdit.RunControl` → `ConfigureRunControl` | Direct worker memory writes, ad-hoc `postMessage` flags, bespoke per-element run commands |
| **Rigid Bodies & Forces** | Columnar 64-byte-aligned SoA tables in shared WASM memory + 480 Hz Symplectic Euler with Euler's gyroscopic term + principal-frame inertia + exact `exp(-c dt)` drag + `FieldForce` / `PlanarGuide` | Per-tick AoS world copies, velocity overwrites, double-precision solver loops, hidden fallback CPUs |
| **Collision Detection** | Dual Persistent 4-wide SIMD Quad-BVH + batched column queries (`box`, `region`, `point`, ordered `segment`) + 4-lane narrowphase (`Sphere`, `Box`, `Plane`, `Cylinder`, `HollowSolid` SDFs, extruded profiles) + speculative CCD | Substep full-tree rebuilds, GJK/EPA/MPR fallbacks, concave triangle meshes for pipes/rings, per-part special collision helpers |
| **Constraints, Drives & Strands** | One `Row` table (`Prismatic` / `Revolute` / `Fixed` / `Spherical` + `MechanicalTransmission` + `TensileSpan` + `DrivenSurface` (`g * qdot * direction`) + sparse `CompliantSurface` + contacts) solved by one island kernel, with solid `ConnectionMaterial` strands | Baumgarte stabilization, a second constraint mechanism beside the row table, drive or work trials and replays, dense `Surfaces × Dynamic` tables, independent belt velocity motors, body-ordinal hinge inference, uncollidable ropes/belts/hoses |
| **Power vs Signal Control** | Conserved `CompiledSupplyGraph` (reachability over compiled supply routes + `dt`-scaled finite stores) vs zero-energy topological N-input `ActivationNetwork` DAG | Logic gates injecting physical energy, fixed `1/120 s` grant duration, cyclic nonmonotone signal loops |
| **Multi-Domain Simulation** | Staged domain passes in the [Physics Core §4 tick order](physics-core-and-soa.md#solver-model) emitting shared Cross-Domain Exchange records into conservative `f32` bulk/remainder stores | Element-specific shortcuts, temperature/pressure setters, free energy creation, summed multi-arrival acoustic gain |
| **Observables & One-Shot Occurrences** | Continuous level state queried from `WorkshopRead` via indexed arbitrary-pair contacts & frame-relative shape sensors; one-shot occurrences on lock-free SPMC `EventRing` | Main-thread frame diffing to infer events, level states pushed as ring events, static-only trigger owners, blocking queues |
| **Real-Time Poses, Animation & Flow** | Unilateral one-way commit (`ENGINE-ONE-WAY-INSTALL`); zero-copy derived-depth `WorkshopPoseRing` (`>= 4/5/7`) + stateless `WorkshopRead` + 60 Hz `AnimationWorker` (`BindingDescriptorId` `1–9`, batched pulse output) | Physics waiting for or faulting on slow animation/renderer receipts, per-target `postMessage` animation samples, decoding `WorkshopResponse` for body poses, dual writers per `(Target, Property)` |
| **Rendering Backend** | Universal WebGL 2 (`drawElementsInstanced`) / WebGPU (`drawIndexed`) GPU-instanced draw batches grouped by `(Mesh, Material)` | Per-body node transform loops, compute shaders, `shader-f16`, synchronous GPU readbacks (`mapAsync`) |
| **Worker Scheduling & Time** | Single `clock-master.js` + `PhysicalTime` (`u64` 480 Hz + `f32` phase) + rational `nq/p` scheduler (`WorkshopTickLoop`) | Browser wall-clock physics `dt`, timer clamps (`setTimeout`), per-worker unsynchronized clocks |

---

## Companion Non-Design Documents

- **Repository Process & Testing:** [Docs Root](../README.md), [Delivery Workflow](../delivery-workflow.md), [Testing Guidance](../testing-guidance.md), [History Recovery](../history-recovery.md)
- **Requirements & Element Specs:** [Requirements](../planning/requirements.md), [Named Elements](../planning/invest/named-elements.md), [Vertical Delivery](../planning/invest/vertical-delivery.md), [General Engine Element Map](../planning/general-engine-element-map.md)

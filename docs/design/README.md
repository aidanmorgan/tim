# Curious Contraptions — Design Documentation Index

This directory (`docs/design/`) is the **single authoritative home for all system, game, physics, animation, rendering, and visual design documentation**. Every core concept has **one document** and **one canonical mechanism**, designed for parallel multi-worker execution, `wasm-simd128` vectorization, and element-free data-driven extensibility.

> **How to Navigate (Progressive Disclosure):**
> 1. Start with **Tier 0** to grasp the Tri-Graph architecture, thread/worker boundaries, and one-way-per-concept rules.
> 2. Read the single **Tier 1–3** document owning the subsystem you are implementing or reviewing.
> 3. Consult **Tier 4** (`visual-and-ux-design` and performance budgets) for visual styling and release qualification bounds.

---

## Tier 0 — System Spine, Isolation & Authoring Foundation

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **1** | [Architecture & Package Isolation](architecture-and-isolation.md) | Tri-Graph parallel workers (`Main` / `Simulation` / `Clock Master` / `Animation`), Balanced Coupling (`coupling.dev`), `elements/<Name>/` isolation invariants, command/query vs SPMC event disruptor, forward-only deletion rules, and live target status (`#current-status`) |
| **2** | [Element Packages, Scenes & Bundles](element-packages-and-bundles.md) | `IPuzzleElementDeclaration`, `.tscn` visual/proxy/locator (`Loc_Port_<Id>` / `SocketWorld`) anatomy, `tools/BundleElements`, `PartRegistry.Load()`, strongly typed `PartId` & package-local ports, 10 declarative record families, port compatibility |
| **3** | [Scene Graph & Run Compilation](scene-graph-and-compilation.md) | Main-thread Logical Machine Graph (`WorkshopConstruction`, `MachinePart`, `WorkshopConnections`), `CellScale = 2^-4 m` (`(Cell + Local) / 16`) & body `Owner`, version-free FlatBuffers (`schemas/workshop_wire.fbs`), 6-step atomic `WorkshopSceneCompiler` Compile-at-Run transaction |

## Tier 1 — High-Performance Parallel Physics Engine (`WASM SIMD128`, 480 Hz Substeps)

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **4** | [Physics Core & SoA Execution](physics-core-and-soa.md) | Compiled World ABI (`PhysicsGpuAbi` `224 B` Header + `PhysicsWorldLayout` 21 Tables), worker execution arrays & `f32x4` aligned SoA (`ENGINE-SOA-SIMD`), `60/120/240 Hz` ticks (`8/4/2 × 480 Hz` substeps), Dual 4-wide SIMD Quad-BVH, analytic narrowphase, DSU parallel islands & sleeping, Symplectic Euler, TGS Soft solve/relax, central friction patches, supported-impact restitution, demand-grown watermark buffers, Game-Grade Numerical Envelope |
| **5** | [Hollow SDF Geometry](hollow-sdf-geometry.md) | Analytic revolved-meridian SDFs (`Tube`, `Frustum`, `Torus`) on static & dynamic bodies, `.tscn` hollow proxy rules, `HollowSolid` / `HollowContactQuery`, seam pruning (`RemoveInternalHollowEdges`), `5 mm` mesh-to-SDF bound |
| **6** | [Constraints, Drives & Transmissions](constraints-drives-and-transmissions.md) | Unified TGS Soft actuation & compliance: 8-row `Prismatic` (`224 B`, spring + bounded servo drive), 10-row `Revolute` (`176 B`, stop, Coulomb friction, supplied velocity drive), `MechanicalTransmission` (`208 B` reaction ABI) & clutches, `TensileSpan` (`112 B`) ropes, `DrivenSurface`, `CompliantSurface` (`64 B` + `32 B` engagement) |
| **7** | [Multi-Domain Simulation & Conservation](multi-domain-simulation.md) | Single canonical solver & cross-domain exchange accounting (`StorePayment`/`SourcePayment` conservative `FiniteEnergyBalance` `f32` bulk/remainder pairs) for Electrical supply/MNA & finite stores, Conserved Fluid/Gas (`SealedGas` `128 B`, `Chamber` `128 B`, `Nozzle`, parallel `Airflow` `144 B` / `RotaryCapture` `64 B`), Optics, Acoustics, Thermal/Phase/Reactions, and Grouped Ionizing Radiation |

## Tier 2 — Discrete Logic, Events, Worker Protocol & Time

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **8** | [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md) | Unified substep-endpoint predicates (`Residence`, `AperturePassage`, `ContactLoad`, `OrientationTilt`, `ContactTrigger`, `IntegrityObserver`, `CoordinateTravel`, gauges), `Independent signal owners` & composable `SignalNodeId`s, zero-energy topological `ActivationNetwork` DAG & tick controllers, and lock-free SPMC `SharedArrayBuffer` `EventRing` (`64 B` header + `SimulationEventKind` `1–11`) |
| **9** | [Worker Transport, Clocks & Lifecycle](worker-transport-and-lifecycle.md) | Host lifecycle (`Building`/`Running`/`Paused`/`Completed`/`Faulted`), `WorkshopCommandRouter` & `ConfigureRunControl`, `M01`–`M28` atomic transactions, Schedule Commit & ordered egress rules, version-free `schemas/workshop_wire.fbs` admission, `WorkshopReliableReadLedger` acks, `WorkshopTickLoop`, single master clock (`clock-master.js`), `PhysicalTime`, exact `nq/p` rational pulses, `WorkshopPoseRing` & `WorkshopClockRing` |

## Tier 3 — Parallel Animation & Universal Instanced GPU Rendering

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **10** | [Animation Engine & Instanced Rendering](animation-and-rendering.md) | Strictly disjoint 3-channel display model with sole property writers (`WorkshopPoseRing` + `SocketWorld`, stateless `WorkshopRead` direct properties, 60 Hz `AnimationWorker` `WorkshopAnimationWire` `104 B` / `AnimationBatch` / `PresentationBinding` / `UniformScale`/`ScaleX/Y/Z` / `Wavefront`), and WebGL 2 → WebGPU GPU instanced draw batches (`ENGINE-INSTANCED-RENDERING`) |

## Tier 4 — Gameplay Tuning, Performance Budgets & Visual Direction

| Order | Concept Document | Scope & Questions Answered |
| :---: | :--- | :--- |
| **11** | [Difficulty & Bounded Assistance](difficulty-and-assistance.md) | Compile-time `Forgiving`/`Balanced`/`Precise` profiles, Run-start quintic placement blend (`6t⁵−15t⁴+10t³`), and declared `ForceRegion` / `PlanarGuide` receiver guides |
| **12** | [Performance & Release Qualification](performance-and-qualification.md) | Parallel worker/GPU frame budgets (`p95 <= 2.5 ms` physics, `<= 2 ms` animation, `<= 1 ms` bridge, `30–144 Hz` pacing), zero steady-state allocations, instancing cost controls, hardware scenario matrix |
| **13** | [Visual & UX Design Direction](visual-and-ux-design.md) | Monument Valley-inspired colour system, typography, sculptural forms, contextual gizmos & dashed projections, mechanism cue behaviors, optical beam palette, and preservation checklist |

---

## One-Way-Per-Concept Rule (Architectural Canon)

No subsystem may introduce a second pathway to achieve any of the following outcomes:

| Concept | The One Canonical Mechanism | Explicitly Forbidden Alternatives |
| :--- | :--- | :--- |
| **Element Definition & Loading** | `elements/<Name>/` (`IPuzzleElementDeclaration` + `.tscn`) → `tools/BundleElements` → `elements/elements.bundle.json` → `PartRegistry.Load()` | Closed part enums, procedural element mesh code, runtime `.tscn` socket searches, second catalogues |
| **State Mutation & In-Run Tuning** | Sequenced commands via `WorkshopCommandRouter`; run-time edits exclusively via `ParameterRunEdit.RunControl` → `ConfigureRunControl` | Direct worker memory writes, ad-hoc `postMessage` flags, bespoke per-element run commands |
| **Rigid Bodies & Forces** | 480 Hz Symplectic Euler + principal-frame inertia + exact `exp(-c dt)` drag + bounded `PlanarGuide`/`ForceRegion` | Velocity overwrites, position teleports, double-precision solver loops, hidden fallback CPUs |
| **Collision Detection** | Dynamic AABB BVH (Dual 4-wide SIMD Quad-BVH target) + closed-form analytic primitives / `HollowSolid` SDFs (`Tube`, `Frustum`, `Torus`) + speculative CCD | Approximate polygonal hull search fallbacks, concave triangle meshes for pipes/rings, per-part special collision helpers |
| **Constraints, Drives & Belts** | TGS Soft `Prismatic` (`224 B`, 8 rows) & `Revolute` (`176 B`, 10 rows) + `MechanicalTransmission` (`208 B`) + `TensileSpan` (`112 B`) + `DrivenSurface` (`g * qdot * direction`) + `CompliantSurface` (`64 B`) | Non-TGS spring hacks, independent belt velocity motors, separate springboard solvers, body-ordinal hinge inference |
| **Power vs Signal Control** | Conserved `CompiledSupplyGraph` (reachability + MNA + finite stores) vs zero-energy topological `ActivationNetwork` DAG | Logic gates injecting physical energy, cyclic unbuffered signal loops |
| **Fluid, Gas, Optical, Thermal, Acoustic, Radiation** | Staged domain passes in the [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order) emitting shared Cross-Domain Exchange records into finite-store proportional scaling | Element-specific shortcuts, temperature/pressure setters, free energy creation |
| **Observables & One-Shot Occurrences** | Continuous state queried from `WorkshopRead`; one-shot occurrences published to lock-free SPMC `SharedArrayBuffer` `EventRing` | Main-thread frame diffing to infer events, level states pushed as ring events, blocking event queues |
| **Real-Time Poses & Animation** | `WorkshopPoseRing` (`PoseReader` direct feed `ENGINE-WIRE-ABI`) + stateless `WorkshopRead` (direct mappings) + 60 Hz `AnimationWorker` (`WorkshopAnimationWire` `104 B` + single scalar `UniformScale` mapped to declared axis) | Multiple writers to the same `(Target, Property)`, mixing telemetry `PhysicsMotionRead` with real-time pose interpolation, browser-thread animation timers |
| **Rendering Backend** | Universal WebGL 2 / WebGPU GPU-instanced draw batches (`ENGINE-INSTANCED-RENDERING`) grouped by `(MeshID, PipelineID)` | Compute shaders, required half-precision shader extensions, synchronous GPU readbacks (`mapAsync`), unbatched submission loops |
| **Worker Scheduling & Time** | Single `clock-master.js` + `PhysicalTime` (`u64` 480 Hz + `f32` phase) + rational `nq/p` scheduler (`WorkshopTickLoop`) | Browser wall-clock physics `dt`, timer clamps (`setTimeout`), per-worker unsynchronized clocks |

---

## Companion Non-Design Documents

- **Repository Process & Testing:** [Docs Root](../README.md), [Delivery Workflow](../delivery-workflow.md), [Testing Guidance](../testing-guidance.md), [History Recovery](../history-recovery.md)
- **Requirements & Element Specs:** [Requirements](../planning/requirements.md), [Named Elements](../planning/invest/named-elements.md), [Vertical Delivery](../planning/invest/vertical-delivery.md), [General Engine Element Map](../planning/general-engine-element-map.md)

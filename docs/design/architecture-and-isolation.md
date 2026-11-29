# System Architecture, Package Isolation & Balanced Coupling

Apply the [game-fidelity policy](../delivery-workflow.md#game-fidelity) and [testing guidance](../testing-guidance.md) to acceptance: preserve puzzle outcomes, meaningful causal order, stable resting behavior, and lifecycle restoration through decoded semantic outputs—never output hashes or byte-identity pins.

This document is the **sole design authority** for Curious Contraptions. The only permitted architecture is one isolated declaration project per puzzle element, parallel lock-free Tri-Graph execution, typed command/query for every state change and read, and the single-producer/multi-consumer event disruptor for one-shot occurrences.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel Tri-Graph execution topology & project dependency graph.
> - **Level 2 (§2):** Target Invariants (`1–12`) governing package isolation, zero-element assumptions, and single mechanisms.
> - **Level 3 (§3):** Lock-free cross-worker communication rings (`PoseRing`, `EventRing`, `ClockRing`, Commands & Queries).
> - **Level 4 (§4–§5):** Balanced Coupling (`coupling.dev`) metrics and live remediation status (`#current-status`).

Linked authorities: [Design Index](README.md), [AGENTS.md](../../AGENTS.md), [Architecture Spine](../../_bmad-output/planning-artifacts/architecture.md) (AD-13), [Physics Core](physics-core-and-soa.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md).

---

## 1. Parallel Tri-Graph Topology & Project Dependencies

Curious Contraptions separates execution across concurrent, non-blocking contexts communicating strictly via lock-free shared rings and typed wire envelopes with **one-way data flow** (`Main Machine Graph → Physics Graph → Pose Ring / Event Ring → Animation Worker / Renderer`):

1. **Main Thread & Browser Host (`CuriousContraptions` / `CuriousContraptions.web`):** Owns interactive Logical Machine Graph construction, bundle loading, atomic Run compilation, `WorkshopCommandRouter`, `WorkshopSaveCodec`, display interpolation, and WebGL 2 / target WebGPU GPU-instanced presentation (`ENGINE-INSTANCED-RENDERING`).
2. **Simulation Worker (`CuriousContraptions.Simulation`, WASM SIMD128):** Executes all physics, broadphase, narrowphase, constraints, multi-domain networks, and discrete controllers in **480 Hz** substeps (`60`, **120** default, or `240 Hz` committed ticks) with zero JavaScript solver code (`CuriousContraptions.Simulation/wwwroot/worker.ts` ships as `worker.js` strictly for WASM startup and byte transport).
3. **Clock Master Context (`clock-master.ts` / `clock-master.js`):** Dedicated concurrent peer spawned by Simulation to answer `ClockProbe` exchanges on the session clock ring so solver ticks never stall clock synchronization.
4. **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Evaluates declarative cosmetic curves, scalar/scale mappings (`PresentationProperty.UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ` mapped via `AnimationProperty.UniformScale`), and one-shot event cues in parallel without mutating or delaying physics.
5. **Audio Consumer (`ENGINE-ACOUSTIC` target):** Non-blocking consumer of one-shot acoustic occurrences from `EventRing` without back-pressure onto simulation.

```mermaid
graph TD
    subgraph "Abstractions layer (contracts only)"
        GEN["CuriousContraptions.Abstractions"]
        MECH["CuriousContraptions.Abstractions.Mechanical"]
        ELEC["CuriousContraptions.Abstractions.Electrical"]
        FLUID["CuriousContraptions.Abstractions.Fluid"]
        SIG["CuriousContraptions.Abstractions.Signal"]
        MECH --> GEN
        ELEC --> GEN
        FLUID --> GEN
        SIG --> GEN
    end

    subgraph "Element packages (elements/<Name>/)"
        E_RAMP["Ramp"] --> MECH
        E_BATT["Battery"] --> ELEC
        E_PLATE["PressurePlate"] --> MECH
        E_PLATE --> SIG
        E_GATE["PoweredGate"] --> MECH
        E_GATE --> ELEC
        E_COUNT["Counter"] --> SIG
    end

    subgraph "Element-free engine & hosts"
        WEB["CuriousContraptions.web<br/>WASM host & TypeScript rings"]
        MAIN["CuriousContraptions (engine/, ui/)<br/>Machine Graph, authoring, bundle loader, renderer"]
        SIM["CuriousContraptions.Simulation (WASM SIMD worker)"]
        ANIM["CuriousContraptions.Animation.Worker (60 Hz worker)"]
        SHARED_ANIM["CuriousContraptions.Animation<br/>cosmetic evaluators and curves"]
        CORE["CuriousContraptions.Core<br/>compiled capabilities, runtime codecs, simulation"]
        WIRE["CuriousContraptions.FlatBuffers<br/>schemas/workshop_wire.fbs"]
        BUNDLE_LIB["CuriousContraptions.Bundle<br/>bundle schema and validator"]
        WEB --> MAIN
        MAIN --> GEN
        MAIN --> BUNDLE_LIB
        MAIN --> CORE
        SIM --> CORE
        ANIM --> CORE
        CORE --> SHARED_ANIM
        CORE --> WIRE
        CORE --> GEN
        BUNDLE_LIB --> GEN
    end

    subgraph "Build packaging"
        BUILD["tools/BundleElements"]
        E_RAMP --> BUILD
        E_BATT --> BUILD
        E_PLATE --> BUILD
        E_GATE --> BUILD
        E_COUNT --> BUILD
        BUILD --> BUNDLE_LIB
        BUNDLE["elements/elements.bundle.json<br/>(declarations, baked colliders, icons, strings)"]
        BUILD --> BUNDLE
        BUNDLE -.->|"loaded at start-up"| MAIN
    end
```

---

<a id="target-invariants"></a>

## 2. Target Invariants

1. **Project per element.** Each `elements/<Name>/` project is the sole declaration of its element: metadata, typed parameter schema, ports, scene bodies (whose colliders bake from the scene at build time), body and material, domain payloads, events, presentation bindings, `icon.svg`, and Godot `.tscn` scene asset. It references only `CuriousContraptions.Abstractions` and the domain Abstractions it needs (`Mechanical`, `Electrical`, `Fluid`, `Signal`), never the engine or a sibling element. Additional domain Abstractions projects are added only when a new physical domain requires them.
2. **One declaration source.** `tools/BundleElements` discovers packages at build time and writes one element bundle with one schema (`elements/elements.bundle.json`). The runtime loads only that bundle (`PartRegistry.Load()`). There is no second catalogue, no per-element C# table, and no named `PartId` constant in shared code. Element identity in saves and authoring messages is the bundle's typed string `PartId`.
3. **Command/query.** Every mutation is a typed command through `WorkshopCommandRouter` with a sequence number and a receipt. The query side is the published committed read model (`WorkshopRead`), the shared pose ring, and typed queries. Raw `postMessage` flags and console channels are forbidden.
4. **Event disruptor.** One-shot discrete occurrences travel only through the single-producer, multi-consumer event ring (`EventRing`), where each consumer maintains its own cursor. Level states (activation level, latch memory, timer phase, electrical level) are committed-state queries, never ring events and never relayed by main-thread pumps.
5. **Capability-named kernels.** Capability-named kernels and `ActivationNodeKind` values selected by declared data are valid. Element-named event kinds are forbidden; `SimulationEventKind` names capabilities (`Impact`, `Passage`, `ThresholdReached`, `MemoryChanged`, `ContactLoad`, `Captured`, `ElectricalPowered`, `TriggerActivated`, `FiniteWorkReleased`, `IntegrityBroken`, `CoordinateTravelReached`).
6. **Enforcement and maintainability.** Build and static guards reject element-specific type references, identity-selected behavior, and element-named runtime kinds in shipping shared-engine sources outside `elements/` (authoring, compiler, and worker code alike), with no exception whitelist. Opaque IDs at declared authoring/save boundaries remain valid. All production and tool C# code enforces Maintainability Index ≥ 20 (`CA1505`), Cyclomatic Complexity ≤ 25 (`CA1502`), and IL-verified Balanced Coupling across project boundaries (`VerifyPolicy --maintainability`).
7. **No fixed capacities.** Declared physics, worker, wire, and presentation tables retain actual logical scene counts; mutable backing storage starts at common category defaults and grows geometrically at 75% watermarks from actual demand. Interaction state remains logically sparse. Worst-case owner × target state reservations and arbitrary population ceilings are forbidden; checked representation and available memory are the only bounds.
8. **No format versioning.** Wire, save, trace, and bundle formats carry no version field and no version check; there is one schema per bundle (`schemas/workshop_wire.fbs`). Invalid input is rejected atomically by structural validation (FlatBuffers verifier, checked sizes and lengths, defined enums, finite ranged values, zero reserved padding, and resolving references). A rejected save is reported to the player and never migrated.
9. **Forward-only replacement.** Each slice deletes the obsolete code its new path supersedes in the same slice. No mixed old/new paths, compatibility shims, aliases, dual loaders, fallbacks, or migrations are permitted; git history is the permanent archive.
10. **One mechanism per concept.** No two mechanisms may perform the same engine role (for instance: a second belt motor alongside `DrivenSurface` + `Revolute`, direct body velocity setters alongside TGS Soft drives, a second animation scheduler on the main thread, or dual pose channels).
11. **Explicit local handles and composable contracts.** Every binding—run controls, mechanical endpoints, driven surfaces, rope guides, sensors, planar guides, composable `SignalNodeId`s, and presentation targets—resolves an explicit declared local capability, coordinate, carrier, region, or node handle rather than inferring a hinge from a body ordinal, selecting the first matching row, or discovering physical owners from cosmetic animation tracks. Package-local typed port identities decouple from closed domain, direction, and role enums so an element may declare multiple ports of the same role.
12. **Uniform target selection, full joint frames, and decoupled animation mappings.** Contact triggers and contact-work descriptors evaluate declared `TargetSelector` policies (`AllDynamic`, `AllPayloads`, `NamedBody`) identically in Free Workshop and authored puzzles. Articulated child initial transforms compose both base and moving local joint frames and initial scalar coordinates. Presentation bindings independently declare source observation/event, typed value/state mapping, curve/overlap semantics, and sole target writer in package data.

### 2.1 Planning and Acceptance Gate
The [BMAD design guide](../../_bmad/custom/element-free-engine-design.md) operationalizes these invariants, and the [review policy](../../_bmad/custom/element-free-engine-review.md) owns phase evidence, scope, and verdicts.

---

<a id="2-communication-rings-commands-and-queries"></a>

## 3. Lock-Free Communication: Rings, Commands & Queries

Workers (Simulation, Clock Master, Animation, and Audio) and the main thread communicate exclusively through pre-allocated `SharedArrayBuffer` rings, typed commands with receipts, and committed-state queries. Direct cross-worker heap references, ad-hoc `postMessage` payloads, unstructured event buses, mutable global state, and backchannels are forbidden.

| From \ To | Simulation worker | Animation worker | Audio consumer | Main thread (renderer/UI) |
| :--- | :--- | :--- | :--- | :--- |
| **Main thread** | Commands (`WorkshopCommandRouter`) | Commands | Commands | — |
| **Simulation worker** | — | Event ring; committed read | Event ring | Pose ring, event ring, committed read, receipts |
| **Animation worker** | *(forbidden: one-way)* | — | *(forbidden)* | Animation output (`WorkshopAnimationWire`) |
| **Audio consumer** | *(forbidden: one-way)* | *(forbidden)* | — | Status |

### 3.1 Pose Ring (`SharedArrayBuffer`)
Committed body poses stream through a lock-free `SharedArrayBuffer` ring (`WorkshopPoseRing` / `pose-ring.ts`) with monotonic `Int64` sequence counters (`2k` = readable, `2k+1` = writing). Each slot has a `16 B` header (`Sequence I64` +0, `TimestampNanoseconds I64` +8) followed by `64 B` per body (`px/py/pz/pad`, `qx/qy/qz/qw`, `vx/vy/vz`, `flags`, `GpuBodyId` at `+48`). Bootstrap reserves `16` bodies across `3` slots; installation prepares geometric capacity before epoch commit, keeping logical counts authoritative, while `ENGINE-WIRE-ABI` / `ENGINE-WASM-THREADS` extend this to derived multi-buffer depth read directly by presentation without JS copies.

### 3.2 Commands, Queries & `ConfigureRunControl`
- **Commands:** Typed (`WorkshopCommandKind`), sequence-checked by `WorkshopCommandRouter`, validated at the domain boundary, and answered with a receipt.
- **Queries:** Side-effect-free reads via the committed read model (`WorkshopRead`), typed queries, and the pose ring.
- **In-run parameters (Single Path):** A package binds `ParameterRunEdit.RunControl` to an explicit local capability instance and `RunControlLane` (`SourceEnable`, `RevoluteDriveTarget`, etc.); Run compiles the run-control table `(id, owner, lane, lane index, declared bounds)`; `ConfigureRunControl` updates the target for the next committed step, rejecting out-of-range scalars.
- **Articulated sockets:** Drawn links resolve world endpoints dynamically from committed body poses and body-frame socket anchors (`SocketWorld`).

### 3.3 Event Ring (Single-Producer / Multi-Consumer Disruptor)
One-shot discrete occurrences publish once at commit to the SPMC ring (`EventRingBuffer` / `EventRingMemory`). The producer advances a monotonically increasing global sequence; each consumer (`AnimationWorker`, UI, Audio) tracks its own cursor without allocation.
- **Layout & growth:** `64 B` header (`Capacity`, `SlotBytes`, `Epoch`, `WriteSequence`) and `64 B` `SimulationEventRecord` slots guarded by whole-word atomic seqlocks. Rings start at `32` slots and grow geometrically (doubling at the 75% prospective-demand watermark over the 0.5 s retention horizon plus pending publication) before joint world/event commit.
- **Epoch & cursor semantics:** Same-epoch growth preserves surviving history, sequence numbers, and consumer cursors; discarded candidates publish nothing. New epochs reset sequences and cursors cleanly.
- **Consumer rules:** Animation consumes at the start of `Service` from each record's physical `EventTime`; UI goal wake holds notification until the matching committed tick.

### 3.4 Session Clock Ring (`SharedArrayBuffer`)
Clock probes travel on a dedicated `1024 B` `SharedArrayBuffer` ring (`WorkshopClockRing`: `32 B` header + three `256 B` slots for `Browser`, `Animation`, and `Simulation` derivation) signaled via `Atomics.notify` / `Atomics.waitAsync` and answered by `clock-master.js`. Simulation performs bounded `Atomics.wait` (`<= 2 ms` per wait) during startup qualification and periodic `100 ms` derivation checks (`clock-ring.ts`, `WorkshopClockDerivation.cs`). The Simulation–Animation `MessagePort` carries only reliable schedule controls (`Prepare`/`Prepared`/`Commit`/`Applied`/`Abort`), committed reads, and event ring updates.

---

<a id="3-balanced-coupling-couplingdev"></a>

## 4. Balanced Coupling (`coupling.dev`)

Architecture decisions follow Vlad Khononov's **Balanced Coupling** model ([coupling.dev](https://coupling.dev)):
$$\text{BALANCE} = (\text{STRENGTH} \oplus \text{DISTANCE}) \lor \neg\text{VOLATILITY}$$
- **Worker boundaries (High distance):** Carry only Contract Coupling (`schemas/workshop_wire.fbs` FlatBuffers schemas, `PhysicsGpuAbi`, atomic shared-memory ring layouts). `worker.ts` / `worker.js` holds zero element dimensions or sensing logic.
- **Element boundaries (High distance):** Each `elements/<Name>/` package integrates strictly via Contract Coupling to Abstractions (`IPuzzleElementDeclaration`). Intrusive and functional coupling are forbidden; `VerifyPolicy --maintainability` verifies IL coupling compliance automatically.
- **Sibling isolation:** Elements never reference sibling elements; runtime interaction executes exclusively through shared engine capabilities (`TargetSelector`, contacts, typed port connections).

---

<a id="current-status"></a>

## 5. Current Status & Target Remediation

> [!NOTE]
> Live delivery progress, active blockers, and next acceptance checks are tracked in [TODO.md](../../TODO.md). Sections 1–4 above define the target design; this section points to active remediation and open engine-first stories tracked in [epics.md](../../_bmad-output/planning-artifacts/epics.md).

### 5.1 Isolation & Remediation Specs (`9A.45` / `9A.46`)
The [9A.45 publication receipt](../../_bmad-output/implementation-artifacts/spec-9a-45-element-isolation.md#publication-receipt--30-october-2026) and follow-on `9A.46` isolation specs ([route guides](../../_bmad-output/implementation-artifacts/spec-9a-46a-declared-route-guides.md), [interaction targets](../../_bmad-output/implementation-artifacts/spec-9a-46b-declared-interaction-targets.md), [joint frames](../../_bmad-output/implementation-artifacts/spec-9a-46c-declared-joint-frames.md), [package-local ports](../../_bmad-output/implementation-artifacts/spec-9a-46d-package-local-ports.md), [mechanical bindings](../../_bmad-output/implementation-artifacts/spec-9a-46e-mechanical-coordinate-bindings.md), [driven surfaces](../../_bmad-output/implementation-artifacts/spec-9a-46f-driven-surface-bindings.md), [composable signals](../../_bmad-output/implementation-artifacts/spec-9a-46g-composable-signal-nodes.md)) record the isolation closures under [Epic 9A](../../_bmad-output/planning-artifacts/epics.md#epic-9a-sole-architecture-conformance-project-per-element-commandquery-event-disruptor).

### 5.2 Open Engine Features Stated as Target
Open engine capabilities referenced across design docs carry explicit story owners in [epics.md](../../_bmad-output/planning-artifacts/epics.md#engine-first-capability-stories-21-november-2026):
- **Memory & Vectorization (`ENGINE-SOA-SIMD`, `ENGINE-TICK-ALLOCATION`):** Flat 64-byte aligned SoA tables & `f32x4` contact/broadphase lanes expanding current `SoftConstraint.Solve4` vectorization across full broadphase and manifold blocks with zero steady-state allocations.
- **Spatial & Islands (`ENGINE-SPATIAL-QUERIES`, `ENGINE-ISLANDS-SLEEP`, `ENGINE-PARALLEL-ISLANDS`, `ENGINE-TUNNEL-QUALIFICATION`):** Persistent Dual Quad-BVH, velocity fattening, ordered segment casts, canonical pair sorting, DSU islands/sleeping, parallel dispatch, and non-sphere CCD qualification.
- **Multi-Domain & Capabilities (`ENGINE-CAPABILITY-INSTANCES`, `ENGINE-COMPLIANT-FRICTION`, `ENGINE-FIELD-FORCE`, `ENGINE-SUPPLY-DEMAND`, `ENGINE-SENSOR-VOLUMES`, `ENGINE-CONTACT-OBSERVATIONS`, `ENGINE-PROFILE-COLLIDER`, `ENGINE-OPTICAL`, `ENGINE-THERMAL`, `ENGINE-GAS-NETWORK`, `ENGINE-LIQUID`, `ENGINE-ACOUSTIC`):** Sparse compliant engagement (replacing dense `CompliantSurfaces × Dynamic`) & tangential friction, driven-surface demand debiting, region force regions, in-tick shape sensing, optical/thermal/gas-network/liquid/acoustic domain passes, and extruded convex profiles.
- **Wire & GPU Instancing (`ENGINE-WIRE-ABI`, `ENGINE-WASM-THREADS`, `ENGINE-INSTANCED-RENDERING`):** Derived multi-buffered `WorkshopPoseRing` read directly by presentation (`PoseReader` integration replacing `WorkshopPoseHistory` polling) and universal WebGL 2 / WebGPU GPU instanced draw batches grouped by `(MeshID, PipelineID)`.

Browser E2E and hardware performance qualification remain explicitly pending at their named post-catalogue and release gates.

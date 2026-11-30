# System Architecture, Package Isolation & Balanced Coupling

Apply the [game-fidelity policy](../delivery-workflow.md#game-fidelity) and [testing guidance](../testing-guidance.md) to acceptance: preserve puzzle outcomes, meaningful causal order, stable resting behavior, and lifecycle restoration through decoded semantic outputs—never output hashes or byte-identity pins.

This document is the **sole design authority** for Curious Contraptions. The only permitted architecture is one isolated declaration project per puzzle element, parallel lock-free Tri-Graph execution over shared WebAssembly memory, unilateral one-way physics commits, schema-generated boundaries, typed command/query for state mutation and read, and the single-producer/multi-consumer event disruptor for one-shot occurrences.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel Tri-Graph execution topology & project dependency graph.
> - **Level 2 (§2):** Target Invariants (`1–14`) governing package isolation, zero-element assumptions, single-schema generation, and unilateral commit.
> - **Level 3 (§3):** Lock-free cross-worker communication rings (`PoseRing`, `EventRing`, `ClockRing`, Commands, Batched Animation & Queries).
> - **Level 4 (§4–§5):** Balanced Coupling (`coupling.dev`) metrics and open engine-story tracking (`#current-status`).

Linked authorities: [Design Index](README.md), [AGENTS.md](../../AGENTS.md), [Architecture Spine](../../_bmad-output/planning-artifacts/architecture.md) (AD-13), [Physics Core](physics-core-and-soa.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md).

---

## 1. Parallel Tri-Graph Topology & Project Dependencies

Curious Contraptions separates execution across concurrent, non-blocking contexts communicating strictly via lock-free shared memory (`SharedArrayBuffer` / WASM shared linear memory) and schema-generated wire envelopes with **strictly one-way data flow** (`Main Machine Graph → Physics Graph → Shared Pose/Event Feeds → Animation Worker / Instanced GPU Renderer`):

1. **Main Thread & Browser Host (`CuriousContraptions` / `CuriousContraptions.web`):** Owns interactive Logical Machine Graph construction, bundle loading, atomic Run compilation, `WorkshopCommandRouter`, `WorkshopSaveCodec`, display interpolation, and **universal WebGL 2 / WebGPU GPU-instanced presentation** (`gl.drawElementsInstanced` / `renderPass.drawIndexed`) grouped by `(Mesh, Material)`.
2. **Simulation Worker (`CuriousContraptions.Simulation`, WASM Threads + `wasm-simd128`):** Built with Full-AOT (`LLVMOnly`) + WebAssembly threads over shared linear memory under mandatory `crossOriginIsolated`. Executes all physics, broadphase, narrowphase, constraints, multi-domain networks, and discrete controllers in **480 Hz** substeps (`60`, **120** default, or `240 Hz` committed ticks) across a deterministic island worker pool (`1..N` threads committed in canonical island order) with zero JavaScript solver code (`worker.ts`/`worker.js` is runtime bootstrap and message forwarding only).
3. **Clock Master Context (`clock-master.js`):** Dedicated concurrent peer spawned by Simulation to answer `ClockProbe` exchanges on the session clock ring so solver ticks never stall clock synchronization.
4. **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Evaluates declarative cosmetic curves, `BindingDescriptorId`-keyed transitions, scalar/scale mappings (`PresentationProperty.UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ` mapped via `AnimationProperty.UniformScale`), acoustic `Wavefront` lifecycles, and one-shot event cues in parallel, emitting **one batched shared output table per pulse** without mutating or delaying physics.
5. **Audio Consumer (`ENGINE-ACOUSTIC`):** Non-blocking consumer of one-shot acoustic occurrences from `EventRing` without back-pressure onto simulation.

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
        MAIN["CuriousContraptions (engine/, ui/)<br/>Machine Graph, authoring, bundle loader, instanced renderer"]
        SIM["CuriousContraptions.Simulation (WASM Threads + SIMD128 worker)"]
        ANIM["CuriousContraptions.Animation.Worker (60 Hz worker)"]
        SHARED_ANIM["CuriousContraptions.Animation<br/>cosmetic evaluators and curves"]
        CORE["CuriousContraptions.Core<br/>compiled capabilities, SoA solver and events"]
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
        BUNDLE["elements/elements.bundle.json<br/>(declarations, materials, baked colliders, icons, strings)"]
        BUILD --> BUNDLE
        BUNDLE -.->|"loaded at start-up"| MAIN
    end
```

---

<a id="target-invariants"></a>

## 2. Target Invariants

1. **Project per element.** Each `elements/<Name>/` project is the sole declaration of its element: metadata, typed parameter schema, ports, scene bodies (whose colliders bake from the scene at build time), body and material, domain payloads, events, presentation bindings, `icon.svg`, and Godot `.tscn` scene asset. It references only `CuriousContraptions.Abstractions` and the domain Abstractions it needs (`Mechanical`, `Electrical`, `Fluid`, `Signal`), never the engine or a sibling element. Additional domain Abstractions projects are added only when a new physical domain requires them.
2. **One declaration source.** `tools/BundleElements` discovers packages at build time and writes one element bundle (`elements/elements.bundle.json`) including declared non-placeable connection materials (`ENGINE-CONNECTION-MATERIALS`). The runtime loads only that bundle (`PartRegistry.Load()`). There is no second catalogue, no per-element C# table, and no named `PartId` constant in shared code.
3. **Command/query.** Every state mutation reaches simulation as a typed sequenced command through `WorkshopCommandRouter` with a command receipt. The query side is the published committed read model (`WorkshopRead`), the shared pose ring (`WorkshopPoseRing`), and typed side-effect-free queries. Raw `postMessage` flags and console channels are forbidden.
4. **Event disruptor.** One-shot discrete occurrences travel only through the single-producer, multi-consumer event ring (`EventRing`), where each consumer maintains its own cursor. Level states (activation level, latch memory, timer phase, electrical level) are committed-state queries, never ring events and never relayed by main-thread pumps.
5. **Unilateral one-way physics commit (`ENGINE-ONE-WAY-INSTALL`).** Physics commits installations, ticks, poses, and events unilaterally without waiting for or stalling on animation or browser `Prepare`/`Applied`/`Presented` receipts. Consumers adopt the newest epoch cleanly on arrival, display committed-state bindings from the first committed sample (never zero-input defaults), hold their last coherent frame when lagging, and keep Animation reads coalesced latest-only in bounded $O(1)$ memory.
6. **Single schema & zero hand-coded boundaries (`ENGINE-WIRE-ABI`, `ENGINE-CAPABILITY-INSTANCES`).** One schema file (`schemas/workshop_wire.fbs`) generates all cross-worker, persistence, and fixed shared-memory `struct`/`table` accessors and wire closed enums in both C# and TypeScript via build-time pinned `flatc` (`25.2.10`). Non-wire closed enums declare once in C# and generate TypeScript mirrors via one build-time C#-to-TS generator. Numeric byte offsets, vtable arithmetic literals, opaque byte blobs (`motion: [uint8]`), and hand-mirrored TypeScript enums are forbidden.
7. **WASM Threads & zero-copy shared memory (`ENGINE-WASM-THREADS`, `ENGINE-SOA-SIMD`).** Simulation tables (64-byte-aligned SoA columns), `WorkshopPoseRing`, and `EventRing` live in shared WASM linear memory written directly in place by C# with zero producer byte copies. `crossOriginIsolated` is mandatory; unisolated environments refuse `Run` explicitly with zero single-thread fallback.
8. **Capability-named sparse contracts.** Kernels and `ActivationNodeKind`/`SimulationEventKind` values name generic capabilities (`PulseCount`, `Memory`, `Level`, `ThresholdReached`, `MemoryChanged` — never element-named kinds). Capabilities are list-valued with local IDs (`ENGINE-CAPABILITY-INSTANCES`), interaction state is sparse (zero dense $O(\text{surfaces} \times \text{bodies})$ allocation), boolean supply nodes accept $N$ inputs, and participation uses declared `TargetMask` filters.
9. **Enforcement and maintainability.** Build and static guards reject element-specific type references, identity-selected behavior, visible meshes used as collider proxies, procedural C# geometry, and element-named runtime kinds outside `elements/`. Production and tool C# code enforces Maintainability Index ≥ 20 (`CA1505`), Cyclomatic Complexity ≤ 25 (`CA1502`), and IL-verified Balanced Coupling (`VerifyPolicy --maintainability`).
10. **No fixed capacities.** Logical scene tables retain exact scene counts while mutable backing storage starts at common category defaults and grows geometrically at `75%` watermarks from actual demand. Checked representation and available memory are the only bounds.
11. **No format versioning.** Wire, save, trace, and bundle formats carry no version field and no version check (`schemas/workshop_wire.fbs`). Invalid input fails structural validation atomically (FlatBuffers verifier, checked sizes, defined enums, finite ranged values, zero reserved padding, and resolving references) with zero migration.
12. **Forward-only replacement & one mechanism per concept.** Each slice deletes obsolete code in the same change (git history is the archive; shims, aliases, dual loaders, and fallbacks are forbidden). No two mechanisms may perform the same role across authoring, solving, wire transport, animation, or rendering.
13. **Explicit local handles and composable contracts.** Run controls, mechanical endpoints, driven surfaces, rope guides, sensors, planar guides, composable `SignalNodeId`s, and presentation `BindingDescriptorId`s resolve explicit declared local handles — never inferring hinges from body ordinals, selecting first matches, or coupling physics to cosmetic state.
14. **Uniform target selection, full joint frames, and decoupled animation mappings.** Target policies evaluate identically in Free Workshop and authored puzzles; articulated transforms compose both base and moving local joint frames plus initial scalar coordinates; presentation bindings independently declare source observation/event, value/state mapping, curve/overlap rule, and sole target writer.

### 2.1 Planning and Acceptance Gate
The [BMAD design guide](../../_bmad/custom/element-free-engine-design.md) operationalizes these invariants, and the [review policy](../../_bmad/custom/element-free-engine-review.md) owns phase evidence, scope, and verdicts.

---

<a id="2-communication-rings-commands-and-queries"></a>

## 3. Lock-Free Communication: Rings, Commands & Queries

Workers (Simulation, Clock Master, Animation, and Audio) and the main thread communicate exclusively through shared memory (`SharedArrayBuffer` / shared WASM linear memory), schema-generated envelopes, typed commands with receipts, and committed-state queries. Direct cross-worker heap object sharing, ad-hoc `postMessage` payloads, unstructured event buses, mutable global state, and backchannels are forbidden.

| From \ To | Simulation worker | Animation worker | Audio consumer | Main thread (renderer/UI) |
| :--- | :--- | :--- | :--- | :--- |
| **Main thread** | Commands (`WorkshopCommandRouter`) | Commands & `Presented` wavefront ACK | Commands | — |
| **Simulation worker** | — | Shared `EventRing`; latest-only coalesced read / feed | Shared `EventRing` | Zero-copy `WorkshopPoseRing`, `EventRing`, committed `WorkshopRead`, command receipts |
| **Animation worker** | *(forbidden: one-way)* | — | *(forbidden)* | Single batched shared animation output table per pulse |
| **Audio consumer** | *(forbidden: one-way)* | *(forbidden)* | — | Status |

### 3.1 Derived-Depth Pose Ring (`WorkshopPoseRing`)
Committed body poses stream in place through lock-free shared memory laid out by FlatBuffers `struct` definitions in `schemas/workshop_wire.fbs` and guarded by whole-word atomic seqlocks (`2k` = readable, `2k+1` = writing). Slot depth derives automatically at `Install` from maximum cadence tick rate and `DelayNanoseconds` ($\text{depth} \ge \text{delayTicks}_{\max} + 2\text{ bracket slots} + 1\text{ write slot}$: e.g. `4` at `60 Hz`, `5` at `120 Hz`, `7` at `240 Hz` for `16.67 ms` delay). Each slot header carries `(sequence, timestamp, epoch, tick, bodyCount)` and each record carries `(pose, linearVelocity, angularVelocity, motion/bracket info, bodyId)`. Simulation writes poses directly from SoA columns (`ENGINE-WASM-THREADS`); the renderer samples bracketing slots atomically with zero allocations and feeds GPU instanced buffers (`ENGINE-INSTANCED-RENDERING`).

### 3.2 Commands, Queries & `ConfigureRunControl`
- **Commands:** Typed (`WorkshopCommandKind`), sequence-checked by `WorkshopCommandRouter`, validated at the domain boundary, and answered with a command receipt.
- **Queries:** Side-effect-free reads via the committed read model (`WorkshopRead`), typed spatial/world queries, and `WorkshopPoseRing`.
- **In-run parameters (Single Path):** A package binds `ParameterRunEdit.RunControl` to an explicit local capability instance and `RunControlLane` (`SourceEnable`, `RevoluteDriveTarget`, etc.); Run compiles the run-control table `(id, owner, lane, lane index, declared bounds)`; `ConfigureRunControl` updates the target for the next committed step, rejecting out-of-range scalars.
- **Articulated sockets:** Drawn strands resolve world endpoints dynamically from committed body poses and body-frame socket anchors (`SocketWorld`).

### 3.3 Event Ring (Single-Producer / Multi-Consumer Disruptor)
One-shot discrete occurrences publish once at commit to the SPMC ring (`EventRingBuffer` / `EventRingMemory`) laid out from `schemas/workshop_wire.fbs`. The producer advances a monotonically increasing global sequence; each consumer (`AnimationWorker`, UI, `Audio`) tracks its own cursor without allocation.
- **Layout & growth:** Fixed header and `SimulationEventRecord` slots guarded by whole-word atomic seqlocks. Rings start at `32` slots and grow geometrically (doubling at the `75%` prospective-demand watermark over the `0.5 s` retention horizon plus pending publication) before joint world/event commit.
- **Epoch & cursor semantics:** Same-epoch growth preserves surviving history, sequence numbers, and consumer cursors; discarded candidates publish nothing. New epochs reset sequences and cursors cleanly.
- **Consumer rules:** Animation consumes at the start of `Service` from each record's physical `EventTime`; UI goal wake holds notification until the matching committed tick.

### 3.4 Session Clock Ring (`SharedArrayBuffer`)
Clock probes travel on a dedicated FlatBuffers-defined `SharedArrayBuffer` ring (`WorkshopClockRing`: header + `Browser`, `Animation`, and `Simulation` derivation slots) signaled via `Atomics.notify` / `Atomics.waitAsync` and answered by `clock-master.js`. Simulation performs bounded `Atomics.wait` (`<= 2 ms` per wait) during startup qualification and periodic `100 ms` derivation checks. The Simulation–Animation `MessagePort` carries only non-blocking epoch notifications, latest-only reads, and event ring updates (`ENGINE-ONE-WAY-INSTALL`).

---

<a id="3-balanced-coupling-couplingdev"></a>

## 4. Balanced Coupling (`coupling.dev`)

Architecture decisions follow Vlad Khononov's **Balanced Coupling** model ([coupling.dev](https://coupling.dev)):
$$\text{BALANCE} = (\text{STRENGTH} \oplus \text{DISTANCE}) \lor \neg\text{VOLATILITY}$$
- **Worker boundaries (High distance):** Carry only Contract Coupling (single-schema `schemas/workshop_wire.fbs` FlatBuffers layouts + C#-to-TS non-wire enums). `worker.ts` / `worker.js` holds zero element dimensions, byte offsets, or sensing logic.
- **Element boundaries (High distance):** Each `elements/<Name>/` package integrates strictly via Contract Coupling to Abstractions (`IPuzzleElementDeclaration`). Intrusive and functional coupling are forbidden; `VerifyPolicy --maintainability` verifies IL coupling compliance automatically.
- **Sibling isolation:** Elements never reference sibling elements; runtime interaction executes exclusively through shared engine capabilities (`TargetSelector` / `TargetMask`, contacts, typed port connections).

---

<a id="current-status"></a>

## 5. Current Status & Target Remediation

> [!NOTE]
> Sections 1–4 specify the **target system architecture**. Live delivery progress, current implementation gaps, and next acceptance checks live in [TODO.md](../../TODO.md); the active engine-first backlog stories that bring current runtime code up to this specification live in [epics.md](../../_bmad-output/planning-artifacts/epics.md#engine-first-capability-stories-21-november-2026) (`ENGINE-SPATIAL-QUERIES`, `ENGINE-CONTACT-OBSERVATIONS`, `ENGINE-SENSOR-VOLUMES`, `ENGINE-ISLANDS-SLEEP`, `ENGINE-ONE-WAY-INSTALL`, `ENGINE-SUPPLY-DEMAND`, `ENGINE-CAPABILITY-INSTANCES`, `ENGINE-WIRE-ABI`, `ENGINE-WASM-THREADS`, `ENGINE-INSTANCED-RENDERING`, `ENGINE-TICK-ALLOCATION`, `ENGINE-SOA-SIMD`, and domain `ENGINE-*` stories).

Isolation closures for [Epic 9A](../../_bmad-output/planning-artifacts/epics.md#epic-9a-sole-architecture-conformance-project-per-element-commandquery-event-disruptor) are recorded in the [9A.45 publication receipt](../../_bmad-output/implementation-artifacts/spec-9a-45-element-isolation.md#publication-receipt--30-october-2026) and follow-on `9A.46` isolation specs ([route guides](../../_bmad-output/implementation-artifacts/spec-9a-46a-declared-route-guides.md), [interaction targets](../../_bmad-output/implementation-artifacts/spec-9a-46b-declared-interaction-targets.md), [joint frames](../../_bmad-output/implementation-artifacts/spec-9a-46c-declared-joint-frames.md), [package-local ports](../../_bmad-output/implementation-artifacts/spec-9a-46d-package-local-ports.md), [mechanical bindings](../../_bmad-output/implementation-artifacts/spec-9a-46e-mechanical-coordinate-bindings.md), [driven surfaces](../../_bmad-output/implementation-artifacts/spec-9a-46f-driven-surface-bindings.md), [composable signals](../../_bmad-output/implementation-artifacts/spec-9a-46g-composable-signal-nodes.md)). Browser E2E and hardware performance qualification remain pending at their named post-catalogue and release gates.

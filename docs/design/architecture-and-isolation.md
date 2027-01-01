# System Architecture, Package Isolation & Balanced Coupling

Apply the [game-fidelity policy](../delivery-workflow.md#game-fidelity) and [testing guidance](../testing-guidance.md) to acceptance: preserve puzzle outcomes, meaningful causal order, stable resting behavior, and lifecycle restoration through decoded semantic outputs—never output hashes or byte-identity pins.

This document is the **sole design authority** for Curious Contraptions. The only permitted architecture is one isolated declaration project per puzzle element, parallel lock-free Tri-Graph execution over shared WebAssembly memory, unilateral one-way physics commits, schema-generated boundaries, typed command/query for state mutation and read, and the single-producer/multi-consumer event disruptor for one-shot occurrences.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel Tri-Graph execution topology & project dependency graph.
> - **Level 2 (§2):** Target Invariants (`1–14`) governing package isolation, zero-element assumptions, single-schema generation, and unilateral commit, and the engine layer model (§2.2).
> - **Level 3 (§3):** Lock-free cross-worker communication rings (tick ring, `EventRing`, Commands, Batched Animation & Queries).
> - **Level 4 (§4–§5):** Balanced Coupling (`coupling.dev`) metrics and open engine-story tracking (`#current-status`).

Linked authorities: [Design Index](README.md), [AGENTS.md](../../AGENTS.md), [Architecture Spine](../../_bmad-output/planning-artifacts/architecture.md) (AD-13), [Physics Core](physics-core-and-soa.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md).

---

## 1. Parallel Tri-Graph Topology & Project Dependencies

Curious Contraptions separates execution across concurrent, non-blocking contexts communicating strictly via lock-free shared memory (`SharedArrayBuffer` / WASM shared linear memory) and schema-generated wire envelopes with **strictly one-way data flow** (`Main Machine Graph → Physics Graph → Shared Pose/Event Feeds → Animation Worker / Instanced GPU Renderer`):

1. **Main Thread & Browser Host (`CuriousContraptions` / `CuriousContraptions.web`):** Built with Full-AOT + `wasm-simd128`; Mono's interpreter stays linked (`LLVMOnlyInterp`) and runs two kinds of code: the wrappers of Godot's native function pointers, which Mono does not compile, and instances of generic methods that the compiler did not find in the code, such as those over our own enums and structs (in the workers too). A page whose other methods are not compiled is not published. Godot's own 2D and 3D physics are switched off (`Dummy` in `project.godot`): the game does not use them, and Godot's build without threads never frees the task groups that each of their steps opens. Nothing on the page may start such a group in every frame. Owns interactive Logical Machine Graph construction, bundle loading, atomic Run compilation, `WorkshopCommandRouter`, `WorkshopSaveCodec`, display interpolation, and **universal WebGL 2 / WebGPU GPU-instanced presentation** (`gl.drawElementsInstanced` / `renderPass.drawIndexed`) grouped by `(Mesh, Material)`.
2. **Simulation Worker (`CuriousContraptions.Simulation`, WASM Threads + `wasm-simd128`):** Built with Full-AOT (`LLVMOnly`) + WebAssembly threads over shared linear memory under mandatory `crossOriginIsolated`. Executes all physics, broadphase, narrowphase, constraints, multi-domain networks, and discrete controllers in **480 Hz** substeps (`60`, **120** default, or `240 Hz` committed ticks) across a deterministic island worker pool (`1..N` threads committed in canonical island order) with zero JavaScript solver code (`worker.ts`/`worker.js` is runtime bootstrap and message forwarding only).
3. **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Evaluates declarative cosmetic curves, `BindingDescriptorId`-keyed transitions, scalar/scale mappings (`PresentationProperty.UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ` mapped via `AnimationProperty.UniformScale`), acoustic `Wavefront` lifecycles, and one-shot event cues in parallel, emitting **one batched shared output table per pulse** without mutating or delaying physics.
4. **Audio Consumer (`ENGINE-ACOUSTIC`):** Non-blocking consumer of one-shot acoustic occurrences from `EventRing` without back-pressure onto simulation.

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
3. **Command/query.** Every state mutation reaches simulation as a typed sequenced command through `WorkshopCommandRouter` with a command receipt. The query side is the published committed read model (`WorkshopRead`) in the shared tick ring, and typed side-effect-free queries. Raw `postMessage` flags and console channels are forbidden.
4. **Event disruptor.** One-shot discrete occurrences travel only through the single-producer, multi-consumer event ring (`EventRing`), where each consumer maintains its own cursor. Level states (activation level, latch memory, timer phase, electrical level) are committed-state queries, never ring events and never relayed by main-thread pumps.
5. **Unilateral one-way physics commit (`ENGINE-ONE-WAY-INSTALL`).** Physics commits installations, ticks, poses, and events unilaterally without waiting for or stalling on animation or browser `Prepare`/`Applied`/`Presented` receipts. Consumers adopt the newest epoch cleanly on arrival, display committed-state bindings from the first committed sample (never zero-input defaults), hold their last coherent frame when lagging, and keep Animation reads coalesced latest-only in bounded $O(1)$ memory.
6. **Single schema & zero hand-coded boundaries (`ENGINE-WIRE-ABI`, `ENGINE-CAPABILITY-INSTANCES`).** One schema file (`schemas/workshop_wire.fbs`) generates all cross-worker, persistence, and fixed shared-memory `struct`/`table` accessors and wire closed enums in both C# and TypeScript via build-time pinned `flatc` (`25.2.10`). Non-wire closed enums declare once in C# and generate TypeScript mirrors via one build-time C#-to-TS generator. Numeric byte offsets, vtable arithmetic literals, opaque byte blobs (`motion: [uint8]`), and hand-mirrored TypeScript enums are forbidden.
7. **WASM Threads & zero-copy shared memory (`ENGINE-WASM-THREADS`, `ENGINE-SOA-SIMD`).** Simulation tables (64-byte-aligned SoA columns), the tick ring, and `EventRing` live in shared WASM linear memory written directly in place by C# with zero producer byte copies. `crossOriginIsolated` is mandatory; unisolated environments refuse `Run` explicitly with zero single-thread fallback.
8. **Capability-named sparse contracts.** Kernels and `ActivationNodeKind`/`SimulationEventKind` values name generic capabilities (`PulseCount`, `Memory`, `Level`, `ThresholdReached`, `MemoryChanged` — never element-named kinds). Capabilities are list-valued with local IDs (`ENGINE-CAPABILITY-INSTANCES`), interaction state is sparse (zero dense $O(\text{surfaces} \times \text{bodies})$ allocation), boolean supply nodes accept $N$ inputs, and participation uses declared `TargetMask` filters.
9. **Enforcement and maintainability.** Build and static guards reject element-specific type references, identity-selected behavior, visible meshes used as collider proxies, procedural C# geometry, and element-named runtime kinds outside `elements/`. Production and tool C# code enforces Maintainability Index ≥ 25 (`CA1505`), Cyclomatic Complexity ≤ 20 (`CA1502`), and Cognitive Complexity ≤ 25 (`S3776`) in `pre-commit` or, for a commit that Git makes without that hook, in [a recorded run](../../_bmad/custom/bmad-loop-protocol.md#proof-of-the-limits), and IL-verified Balanced Coupling (`VerifyPolicy --coupling`). TypeScript has the same three limits (`npm run lint:check`). C# members over a limit when the limits were lowered are on a [shrinking list](../../_bmad/custom/project-engineering-contract.md#e9--maintainability-gate).
10. **No fixed capacities.** Logical scene tables retain exact scene counts while mutable backing storage starts at common category defaults and grows geometrically at `75%` watermarks from actual demand. Checked representation and available memory are the only bounds.
11. **No format versioning.** Wire, save, trace, and bundle formats carry no version field and no version check (`schemas/workshop_wire.fbs`). Invalid input fails structural validation atomically (FlatBuffers verifier, checked sizes, defined enums, finite ranged values, zero reserved padding, and resolving references) with zero migration.
12. **Forward-only replacement & one mechanism per concept.** Each slice deletes obsolete code in the same change (git history is the archive; shims, aliases, dual loaders, and fallbacks are forbidden). No two mechanisms may perform the same role across authoring, solving, wire transport, animation, or rendering.
13. **Explicit local handles and composable contracts.** Run controls, mechanical endpoints, driven surfaces, rope guides, sensors, planar guides, composable `SignalNodeId`s, and presentation `BindingDescriptorId`s resolve explicit declared local handles — never inferring hinges from body ordinals, selecting first matches, or coupling physics to cosmetic state.
14. **Uniform target selection, full joint frames, and decoupled animation mappings.** Target policies evaluate identically in Free Workshop and authored puzzles; articulated transforms compose both base and moving local joint frames plus initial scalar coordinates; presentation bindings independently declare source observation/event, value/state mapping, curve/overlap rule, and sole target writer.

### 2.1 Planning and Acceptance Gate
The [BMAD design guide](../../_bmad/custom/element-free-engine-design.md) operationalizes these invariants, and the [review policy](../../_bmad/custom/element-free-engine-review.md) owns phase evidence, scope, and verdicts.

<a id="engine-layer-model"></a>
### 2.2 Engine Layer Model

The Simulation worker's engine is nine layers, L0–L8, with L2 split by rate into L2T and L2S, plus the step scheduler **S**. Each layer owns one responsibility, reads named input tables and writes named output tables; those tables are the only interface between layers. Below L1 no layer knows element identity: L1 resolves package-local handles, and every law a lower layer applies takes its parameters from L1 tables. Numeric laws live in the linked [Physics Core](physics-core-and-soa.md) sections.

| Layer | Responsibility | Reads | Writes | Must not know |
| :--- | :--- | :--- | :--- | :--- |
| **L0 Declarations** | Package data: bodies, joints, colliders, materials and capability instances | The bundle | `BodyDecl{localId, motion, massFrame}` declared independently of joints; `JointDecl{kind, bodyA, bodyB, frameA, frameB, rowParams}`, every joint naming both bodies ([Element Packages §4](element-packages-and-bundles.md#element-bundle-schema-contract)); `ColliderDecl{body, shape, params, material, mask}`; capability lists | The engine, rows, the kernel |
| **L1 Compile/admission** | Validate, resolve local handles and pack static tables at Run ([Scene Graph](scene-graph-and-compilation.md)) | L0, the construction, parameters | `Bodies{invMass, invInertia, principalFrame, drag, motion, owner}`; `Colliders{shape, params, body, material, mask, coordinateBinding, shapeEpoch}`; `Joints{kind, bodyA, bodyB, frames, rowTemplates}`; `Couplings`; `Spans`; `Drives{coordinate, effortLimit, maxSpeed, powerRating, supply}`; `Actuators` (`FiniteWorkActuator`); `ContactWorks`; `AirflowSources`; `ElectricalSources`; `Blades`; `Surfaces`; `Regions`; `Stores`; `Networks`; `Sensors`; `TopologyVariants{handle, removed, fragments}` | Row order, islands, the kernel; it never chooses a law, default or target by element identity |
| **L2T Tick domain** | Signal DAG, supply reachability, grants and acoustic emission at tick start; optical, radiation, thermal, phase, burn and blast after the last substep | Committed tick $n-1$ state (tick start); final tick-$n$ poses (after the last substep) | `DriveCommand{consumer, target, effortLimit}`; `Grant{consumer, joules}`; `ExternalImpulse` (blasts, applied at the next tick's first substep); `ShapeDelta`; `MassDelta`; `WakeRequest` | Rows, contacts, islands |
| **L2S Substep loads** | Gas, liquid and granular steps, airflow loads, field forces, buoyancy, `PlanarGuide` accelerations, gravity and drag; the row sources of chamber pistons and rotary capture | Substep-start state, L1 and L2T tables, and L8's committed ledger of the previous substep (a shaft-paid jet's allowance, recorded per airflow source, [Multi-Domain §4](multi-domain-simulation.md#4-conserved-fluid-gas-airflow--granular-subsystem), a [shaft-paid supply source](multi-domain-simulation.md#shaft-paid-source)'s collected work and lane draws, and a rotary capture row's committed driving impulse, for its blade force and nozzle reaction, [one mechanism](multi-domain-simulation.md#rotary-capture-one-mechanism)) | `ExternalImpulse{body, Δp, ΔL, payer}`; `RowSource{sourceHandle, rowIndex, bodies, k, c, vTarget, bounds}`, written to the one `RowSources` table, `sourceHandle` the L1 handle, with its L1 table, of the declaration that emits the record and `rowIndex` that declaration's own index for the row, fixed by the declaration, so a record keeps its identity across substeps whatever other sources emit and never takes it from its slot in the table; L2S writes the records in [Physics Core §4](physics-core-and-soa.md#solver-model) step 1's order (chamber pistons, then rotary capture), each step's in the L1 handle order of the declarations that emit them; `SubstepBudget{consumer, joules}`; `ShapeDelta`; `MassDelta`; `WakeRequest` | Rows, λ, islands |
| **L3 Geometry/queries** | Broadphase, narrowphase, CCD, seam pruning, manifold reduction and batched queries | Substep poses, L1 colliders (coordinate-bound geometry reads its coordinate from body poses) | `Manifold{pairKey, points{p, n, gap, featureId, anchors}, materialPair, surfaceRef, validityKind}`; query spans | Rows, joints, elements |
| **L4 Row assembly** | Turn joints, couplings, spans, drives, actuators, `ContactWork` releases, airflow sources, shaft-paid supply sources, blades, surfaces, manifolds and L2S row sources into the one [`Row` table](physics-core-and-soa.md#row-table) and resolve every budget to a numeric row bound each substep | L1–L3 tables, `DriveCommand`, `Grant`, `SubstepBudget`, `RowSource`, and L8's committed ledger of the previous substep (work debited this tick, store balance) | `Row` table | Elements, islands, the kernel's method |
| **L5 Partition** | One DSU over active rows (every awake body without rows is a singleton island), sleep, canonical order, warm start from the row's own slot of the [lasting table](physics-core-and-soa.md#row-life) | `Row` table, `WakeRequest`, the previous substep's committed λ and row states | `Island{bodies, rows}`; `warm{λ, rowState}`; `sleepState` | Row semantics, the kernel's method |
| **L6 Kernel** | One pass over one view, an awake island (Push, Relax) or a restitution group (PostBounce, Kick), through the [kernel contract](physics-core-and-soa.md#kernel-contract) `Solve(view, pass)` | The view, pass | `λ`, `Δv`, `rowStatus` | Elements, domains, row families |
| **L7 Integrate/post** | Integrate and clamp, Euler's gyroscopic term (each body turned by its midpoint spin, then its angular momentum carried to the integrated orientation, [Physics Core §5.4](physics-core-and-soa.md#gyroscopic-term)), discard non-finite candidates, the validity `rowMask`, restitution groups, the restitution energy cap, kick-row admission and the Kick pass's payment limit | Velocities, λ, poses, L3 validity, store balances for kick rows | Poses, velocities, `rowMask`, capped Δv | Elements |
| **L8 Commit/observe** | Reactions, travel and work ledgers, contact observations, sensors, committed breaks (seam 4), events and rings | Final λ, poses, ledgers | Committed tables; `TopologyDelta{handle, variant}`; `WakeRequest`; events; tick ring; `EventRing`; `WorkshopRead` | Kernel internals |

**Step scheduler S.** S is a sequencing contract with no state of its own. It runs the layers in the order of [Physics Core §4](physics-core-and-soa.md#solver-model), runs L6 for the Push, Relax, PostBounce and Kick passes in turn with L7 between them, and carries the named tables across pass, substep and tick boundaries. S never restores a committed state and never re-runs a layer over a result it has committed: no trial substep, replay or bisection of time exists anywhere in the engine. Within the Kick pass alone, a group whose stores cannot pay is solved a second and last time from the same start, and one of the two results is committed ([Physics Core §5.6](physics-core-and-soa.md#kick-solves)).

**Acyclicity.** No layer invokes another layer, and no layer reads a table that a higher layer writes later in the same substep. L6 and L7 alternate only under S, which hands L7's poses, velocities and `rowMask` to the next L6 pass. Every path back to a lower layer crosses a substep or tick boundary as a committed table: `ShapeDelta`/`MassDelta`, `TopologyDelta`, `WakeRequest`, warm state, L8's committed ledger (read by L4 and, for a shaft-paid jet's allowance, a shaft-paid supply source's collected work and lane draws and a rotary capture row's driving impulse, by L2S in the next substep) and the committed state the tick domain reads.

**Seam contracts.**
1. **The tick stage reads committed state.** L2T at tick start reads the committed state of tick $n-1$; L2T after the last substep reads the final tick-$n$ poses, and its results act from tick $n+1$. Neither reads a candidate or in-progress substep.
2. **Sleep wakes through `WakeRequest{bodies, cause}`,** addressed to body handles, never to islands. The one cause list: a row joining the body to an awake body, a speculative contact row included (found by L5 from the rows), a new drive command (its target value changed, [Constraints §2](constraints-drives-and-transmissions.md#declaration-data)) or a supply change, a physical request (a hold release and the like), an `ExternalImpulse`, a row source starting on the body (a `DrivenSurface` starting), a change since it fell asleep of the net L2S load on the body (a field or region activating, airflow, a liquid or granular load) whose vector change of force exceeds $2^{-13}(|\mathbf{F}| + m\,g_{\text{ref}})$ or of torque about its centre of mass exceeds $2^{-13}(|\boldsymbol{\tau}| + m\,g_{\text{ref}}\,r_{\text{body}})$, $|\mathbf{F}|$ and $|\boldsymbol{\tau}|$ the net L2S force, gravity included, and the net torque about its centre of mass at sleep, $g_{\text{ref}} = \max(|\mathbf{g}|, 9.81\text{ m/s}^2)$ with $\mathbf{g}$ the scene gravity and $r_{\text{body}}$ the body's bounding radius about its centre of mass, a `ShapeDelta` or `MassDelta` on the body or a touching collider, a `TopologyDelta` of a touching collider, a cut or fracture, and an edit or run-control command. An edit or run-control command wakes only when it changes a committed value; the same value sent again is not a cause (coordinator ruling R5, 20 December 2026). The threshold is rounding-scale, so any real load change wakes the body, and the comparison relies on L2S returning identical loads for identical inputs ([Order & Replay](physics-core-and-soa.md#game-grade-envelope)); its $m\,g_{\text{ref}}$ terms keep it positive when the net L2S load at sleep is zero (a field or buoyancy balancing gravity), so a 4.9 mN force on a 0.1 kg body wakes it there. Airflow loads also wake with no threshold: the airflow step measures how many deliveries reach each body and the magnitudes of the impulse and moment they deliver, and L5 wakes a sleeping body when that count differs from the one it fell asleep with or, once its first substep asleep has recorded the magnitudes, on any difference of them, so a load starting, ending or changing in size wakes the body however small. An awake body compares each substep's load and delivery count with its previous substep's, and a change restarts its sleep count, so the load it sleeps under is the one its quiet window held. The reason is that the catalogue has no floor under an airflow load (a fan's force and its cone coverage both reach 0), so no threshold separates a floating body that should drift from one that should not; a sleeping body's pose and velocity are frozen, so an unchanged source delivers identical bits and wakes nothing (coordinator ruling on D7, 20 December 2026). Every cause that changes a row (a drive command or supply change, a run control, a transmission engaging or opening, a physical request, a cut, a finite-work release) wakes through one rule, [Physics Core's row rule](physics-core-and-soa.md#row-rule): L4's non-contact rows are compared with the previous substep's, and every body of an added, removed or changed row is named for the partition; the previous record is carried state, kept on commit and rolled back on discard. Typed requests remain only for causes that are not row values: L2S writes `ShapeChange` for a mass or shape edit (coordinator review-repair ruling, 20 December 2026). A row source starting on the body (a `DrivenSurface` starting) wakes it through [Physics Core's keep-awake rule](physics-core-and-soa.md#sleep-rule) instead: a row that keeps its island awake wakes a sleeping island that holds it. A [stored island](physics-core-and-soa.md#island-life) has no contact rows in the tables, so there the row that wakes it is the source's own drive row: the source's bodies belong to the stored island, which wakes as a whole. The load and airflow comparisons above also change sleep state. L5 consumes the named bodies at the next partition. Nothing else changes sleep state: only the row rule, the keep-awake rule, the load and airflow comparisons and these typed requests do.
3. **Coordinate-bound geometry is re-checked in L7 as a row mask, not a regroup.** A clipped extrusion's face moves with a joint coordinate (`coordinateBinding`, resolved by L1). After Push integration L7 re-checks every manifold whose anchor lies on coordinate-bound geometry; a manifold whose anchor has left its owning face is masked out of Relax and PostBounce in `rowMask`, and its warm states are not committed. Islands are not rebuilt; Push moved positions only, since Relax starts from the substep-start velocity ([Physics Core §5.5](physics-core-and-soa.md#row-table)), so nothing is undone.
4. **A break is committed in L8 and applied at the next substep boundary.** For each declared fracture limit that breaks under the fracture rule of [Constraints §5](constraints-drives-and-transmissions.md#load-fracture), L8 commits the break: it writes a `TopologyDelta` and the observation an `IntegrityObserver` reads. How a limit is enforced within the breaking substep, as a bound on the link's rows inside the solve or by detection after it, is not fixed by this seam: the [fracture prototype gate](constraints-drives-and-transmissions.md#fracture-prototype-gate) chooses it and records here any layer read it adds. S applies the delta at the next substep boundary, which for a break in a tick's last substep is tick start, before L2T: the removed colliders and rows deactivate and the pre-compiled fragments from `TopologyVariants` activate. The tick stage of the next tick sees the fragments.
5. **Shape, mass and material change travel through one channel.** `ShapeDelta{collider, shapeParams, material, shapeEpoch}` and `MassDelta{body, mass, centreOfMass, principalFrame, principalInertia}` from L2T and L2S are applied by S to the L1 tables at the next substep boundary (at tick start, before L2T, for deltas written after a tick's last substep). A shape change increments the collider's `shapeEpoch`, and as S applies it, it drops the warm state of every row on that collider, contact normals, friction and rolling alike, so a stale warm state never acts. A mass change keeps the rows' warm states; each warm impulse is clamped to its row's current bound (Physics Core §5.5 row laws). A body's velocities across a `MassDelta`, a centre-of-mass shift included, follow the [mass-change rule](physics-core-and-soa.md#mass-change). A non-finite delta, one with a mass or principal moment $\le 0$, or one whose principal moments break the triangle inequality (one moment above the sum of the other two beyond the relative tolerance of [Numeric Representation](physics-core-and-soa.md#numeric-representation)) is refused with a typed reason; a positive mass outside its [admitted range](physics-core-and-soa.md#numeric-representation) is clamped to that range, and principal moments outside theirs are brought into it by scaling all three by one factor, the one nearest 1 that does so (the open upper bound taken as the largest `f32` below $2^{19}$), a delta whose moments no single factor brings into that range being refused with a typed reason; a delta that would make a collider thinner than the [thinnest admitted solid](physics-core-and-soa.md#thinnest-admitted-solid) removes that collider at the same boundary, and one that removes a body's last collider removes the body through a `TopologyDelta` that deactivates its rows, so sensors and goals see the body as absent. A delta on a sleeping body wakes it (seam 2). No layer edits another layer's tables or caches in place.
6. **Restitution and kicks are ordinary passes.** L4 gives each row its PostBounce and Kick targets and pass mask, L7 admits the kick rows and selects the restitution groups, L6 solves the PostBounce pass, and L7 applies the restitution energy cap ([Physics Core §5.6](physics-core-and-soa.md#restitution-pass)); L7 resolves each store's kick split, and for a group holding a kick row L6 solves the Kick pass and L7 scales it to what its releases can pay ([Kick pass](physics-core-and-soa.md#kick-pass); [at most two solves](physics-core-and-soa.md#kick-solves) for a group). Clamp 2 follows each body's last pass.

**Reset** clears every pending `ShapeDelta`, `MassDelta`, `TopologyDelta` and `ExternalImpulse`, all warm state and every epoch, every [fracture window](constraints-drives-and-transmissions.md#fracture-window) sum and hold counter, every drive arrival flag and every region's [`Departing`](physics-core-and-soa.md#finite-work-actuator) phase, and restores the authored state. It does so by one mechanism: Reset re-admits the construction into a fresh engine, so no engine state survives it and there is no Reset-time clear of any carried-state table.

---

<a id="2-communication-rings-commands-and-queries"></a>

## 3. Lock-Free Communication: Rings, Commands & Queries

Workers (Simulation, Animation, and Audio) and the main thread communicate exclusively through shared memory (`SharedArrayBuffer` / shared WASM linear memory), schema-generated envelopes, typed commands with receipts, and committed-state queries. Direct cross-worker heap object sharing, ad-hoc `postMessage` payloads, unstructured event buses, mutable global state, and backchannels are forbidden.

| From \ To | Simulation worker | Animation worker | Audio consumer | Main thread (renderer/UI) |
| :--- | :--- | :--- | :--- | :--- |
| **Main thread** | Commands (`WorkshopCommandRouter`) | Commands & `Presented` wavefront ACK | Commands | — |
| **Simulation worker** | — | Shared `EventRing`; tick ring | Shared `EventRing` | Tick ring (committed `WorkshopRead`), `EventRing`, command receipts |
| **Animation worker** | *(forbidden: one-way)* | — | *(forbidden)* | Single batched shared animation output table per pulse |
| **Audio consumer** | *(forbidden: one-way)* | *(forbidden)* | — | Status |

### 3.1 Tick Ring
Every committed tick is written once, whole, to one ring of N slots, guarded by whole-word atomic sequence locks (`2k` = readable, `2k+1` = writing). Simulation is the only writer and never waits for a reader. The page and the Animation worker read it. [Worker Transport §6](worker-transport-and-lifecycle.md#history-capacity-and-unchanged-ceilings) defines the slot, the depth and the order against messages.

### 3.2 Commands, Queries & `ConfigureRunControl`
- **Commands:** Typed (`WorkshopCommandKind`), sequence-checked by `WorkshopCommandRouter`, validated at the domain boundary, and answered with a command receipt.
- **Queries:** Side-effect-free reads via the committed read model (`WorkshopRead`) and typed spatial/world queries.
- **In-run parameters (Single Path):** A package binds `ParameterRunEdit.RunControl` to an explicit local capability instance and `RunControlLane` (`SourceEnable`, `RevoluteDriveTarget`, etc.); Run compiles the run-control table `(id, owner, lane, lane index, declared bounds)`; `ConfigureRunControl` updates the target for the next committed step, rejecting out-of-range scalars.
- **Articulated sockets:** Drawn strands resolve world endpoints dynamically from committed body poses and body-frame socket anchors (`SocketWorld`).

### 3.3 Event Ring (Single-Producer / Multi-Consumer Disruptor)
One-shot discrete occurrences publish once at commit to the SPMC ring (`EventRingBuffer` / `EventRingMemory`) laid out from `schemas/workshop_wire.fbs`. The producer advances a monotonically increasing global sequence; each consumer (`AnimationWorker`, UI, `Audio`) tracks its own cursor without allocation.
- **Layout & growth:** Fixed header and `SimulationEventRecord` slots guarded by whole-word atomic seqlocks. Rings start at `32` slots and grow geometrically (doubling at the `75%` prospective-demand watermark over the `0.5 s` retention horizon plus pending publication) before joint world/event commit.
- **Epoch & cursor semantics:** Same-epoch growth preserves surviving history, sequence numbers, and consumer cursors; discarded candidates publish nothing. New epochs reset sequences and cursors cleanly.
- **Consumer rules:** Animation consumes at the start of `Service` from each record's physical `EventTime`; UI goal wake holds notification until the matching committed tick.

### 3.4 Time Between Workers
The tick number and the run epoch are the only time that crosses a worker. There is no session clock, and no worker matches its clock to another's. The page paces itself with [its playhead](worker-transport-and-lifecycle.md#playhead). The Simulation–Animation `MessagePort` carries only the schedule's `Prepare`, `Commit` and `Abort` controls, the tick ring's buffer when it is attached or grows, and the event ring.

---

<a id="3-balanced-coupling-couplingdev"></a>

## 4. Balanced Coupling (`coupling.dev`)

Architecture decisions follow Vlad Khononov's **Balanced Coupling** model ([coupling.dev](https://coupling.dev)):
$$\text{BALANCE} = (\text{STRENGTH} \oplus \text{DISTANCE}) \lor \neg\text{VOLATILITY}$$
- **Worker boundaries (High distance):** Carry only Contract Coupling (single-schema `schemas/workshop_wire.fbs` FlatBuffers layouts + C#-to-TS non-wire enums). `worker.ts` / `worker.js` holds zero element dimensions, byte offsets, or sensing logic.
- **Element boundaries (High distance):** Each `elements/<Name>/` package integrates strictly via Contract Coupling to Abstractions (`IPuzzleElementDeclaration`). Intrusive and functional coupling are forbidden; `VerifyPolicy --coupling` verifies IL coupling compliance.
- **Sibling isolation:** Elements never reference sibling elements; runtime interaction executes exclusively through shared engine capabilities (`TargetSelector` / `TargetMask`, contacts, typed port connections).

---

<a id="current-status"></a>

## 5. Current Status & Target Remediation

> [!NOTE]
> Sections 1–4 specify the **target system architecture**. Live delivery progress, current implementation gaps, and next acceptance checks live in [TODO.md](../../TODO.md); the active engine-first backlog stories that bring current runtime code up to this specification live in [epics.md](../../_bmad-output/planning-artifacts/epics.md#engine-first-capability-stories-21-november-2026) (`ENGINE-ROW-KERNEL`, `ENGINE-SPATIAL-QUERIES`, `ENGINE-CONTACT-OBSERVATIONS`, `ENGINE-SENSOR-VOLUMES`, `ENGINE-ISLANDS-SLEEP`, `ENGINE-ONE-WAY-INSTALL`, `ENGINE-SUPPLY-DEMAND`, `ENGINE-CAPABILITY-INSTANCES`, `ENGINE-WIRE-ABI`, `ENGINE-WASM-THREADS`, `ENGINE-INSTANCED-RENDERING`, `ENGINE-TICK-ALLOCATION`, `ENGINE-SOA-SIMD`, and domain `ENGINE-*` stories).

Isolation closures for [Epic 9A](../../_bmad-output/planning-artifacts/epics.md#epic-9a-sole-architecture-conformance-project-per-element-commandquery-event-disruptor) are recorded in the [9A.45 publication receipt](../../_bmad-output/implementation-artifacts/spec-9a-45-element-isolation.md#publication-receipt--30-october-2026) and follow-on `9A.46` isolation specs ([route guides](../../_bmad-output/implementation-artifacts/spec-9a-46a-declared-route-guides.md), [interaction targets](../../_bmad-output/implementation-artifacts/spec-9a-46b-declared-interaction-targets.md), [joint frames](../../_bmad-output/implementation-artifacts/spec-9a-46c-declared-joint-frames.md), [package-local ports](../../_bmad-output/implementation-artifacts/spec-9a-46d-package-local-ports.md), [mechanical bindings](../../_bmad-output/implementation-artifacts/spec-9a-46e-mechanical-coordinate-bindings.md), [driven surfaces](../../_bmad-output/implementation-artifacts/spec-9a-46f-driven-surface-bindings.md), [composable signals](../../_bmad-output/implementation-artifacts/spec-9a-46g-composable-signal-nodes.md)). Browser E2E and hardware performance qualification remain pending at their named post-catalogue and release gates.

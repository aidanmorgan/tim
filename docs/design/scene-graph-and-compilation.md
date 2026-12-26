# Logical Machine Graph & Atomic Run Compilation

This document specifies **how the Main Thread manages editable constructions, player assembly joints, multi-condition goals, version-free saves, and atomically compiles the Logical Scene / Machine Graph into shared-memory SoA Physics and Animation/Rendering graphs** at **Run**.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Main-thread authoring model (`WorkshopGenericInstance`, `MachinePart`, `WorkshopConnections`, `AssemblyJoint`, Blueprints) and edit invariants.
> - **Level 2 (§2):** Stable monotonic `DocumentId` / `U64` identities, `CellScale = 2^-4 m` coordinates, body `Owner` metadata, & `I64` world generations.
> - **Level 3 (§3):** The 6-step deterministic Compile-at-Run transaction, unilateral install, configurable Run length (`<= 300 s`), multi-condition `WorkshopGoalEvaluator`, and capability maturity states.
> - **Level 4 (§4):** Canonical Reset and Construction-Only Save/Load rules (`WorkshopSaveCodec`, single schema `schemas/workshop_wire.fbs`).

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Element Packages & Bundles](element-packages-and-bundles.md), [Physics Core](physics-core-and-soa.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md).

---

## 1. Main-Thread Logical Machine Graph

During **Building** mode, the browser host (`CuriousContraptions` / `CuriousContraptions.web`) manipulates a high-level relational graph built exclusively from `PartRegistry` definitions (`WorkshopGenericInstance` / `MachinePart` instances + typed port/material connections `WorkshopConnection`). Zero solver arrays, contact manifolds, or GPU vertex buffers live inside authoring entities.

- **Hierarchical Components & Articulation:** Placed parts expose a base rigid/static body (`Body = 0`) and zero or more articulated child bodies defined in `.tscn` subtrees (`SceneBodies[Body].Root`) with independent base/moving joint frames (`FrameA`, `FrameB`) and initial scalar coordinates, potentially scaled or conditionally selected by parameter/choice bindings (`ENGINE-PARAMETER-BOUND-FRAMES`, `ENGINE-PARAMETER-COMBINATIONS`).
- **Player Assembly Joints (`ENGINE-ASSEMBLY-JOINTS`):** Two separately placed parts may join at typed attachment sockets (`mount` rigid or pin — optionally fracture-limited — connected to `point`, multiple mounts allowed per point). Connected mount/point bodies suppress mutual collision cleanly, add zero Run-start impulse, support signal-commanded one-way release, and restore at `Reset`.
- **Canonical Quantized Spatial Grid (`CellOrigin` + `LocalPosition`):** Placements store integer cell indices `CellOrigin` (`I32×3` in $[-1024, 1024]$ at `CellScale.Metres = -4`, i.e., $1/16\text{ m}$ per cell) paired with `LocalPosition` (`f32×3` in $[-0.5, 0.5)$, clamping $+1024$ edge to $0.0$) and unit `CanonicalRotation` quaternions:
  $$\mathbf{p}_{\text{world}} = \frac{\mathbf{Cell} + \mathbf{Local}}{16.0}\text{ m} \quad \in [-64, +64]\text{ m}$$
  This preserves uniform sub-millimetre mantissa resolution across the entire $128\text{ m}$ workbench envelope.
- **Reusable Blueprints & Sandbox Tools:** Multi-selection assemblies package placed parts and internal valid typed connections into reusable blueprints with fresh monotonic IDs on instantiation and exposed external ports, keeping demonstrated puzzle solutions strictly separate from playable puzzle definitions.
- **Building Edits & Initial Overlap Rejection:** `Create`, `Replace`, `Move`, `Remove`, `Connect`, `Disconnect`, parameter/choice/material edits run only in `Building` mode inside atomic undoable steps. Initial interpenetration between dynamic payloads or hollow fixtures (`0.1 mm` placement tolerance), straight static strands crossing non-endpoint colliders (`ENGINE-CONNECTION-MATERIALS`), or excluded parameter combinations (`ENGINE-PARAMETER-COMBINATIONS`) reject atomically.

---

<a id="stable-identities-and-construction"></a>
## 2. Stable Identities, Ownership & Deterministic Order

- **Document & Monotonic Allocator:** Every construction owns a nonzero 128-bit `DocumentId` and a transactional monotonically increasing `U64` identity allocator shared across entities, bodies, colliders, joints, connections, capabilities, observables, targets, and goals. Deleted IDs are never reissued; failed edit or compile candidates roll back allocator state identically.
- **Explicit Body `Owner` Metadata:** Every compiled physical body declares a required typed `Owner` referring directly to a self-owned root body (standalone environment bodies own themselves; listed package roots are self-owned, and owned children name a listed package root, including pre-compiled inactive fracture fragment companions). Missing, zero, duplicate, or non-root ownership refuses atomically. Constraint edges never establish ownership: legal cyclic/redundant guides never grant foreign frame, hinge, collider, or observer references.
- **Explicit Member & Guide Keys:** Declarations address sub-parts via stable `U32` member keys—never array indices, Godot scene paths, object hashes, or display strings. Tensile junctions carry explicit `RopeGuideId` identities verified against declared body/geometry and unique route use.
- **Registry Handshakes & World Generations:** Bundle, geometry, and puzzle registries carry `U64` keys verified by `SHA256` digests. Simulation sessions carry 128 nonzero bits (`RuntimeSessionId`). Positive signed `I64` world/query generations ($\le \text{I64.MaxValue}$) qualify installed IDs (Reset and Load advance world generation, invalidating stale work); Animation maintains its own independent positive `U64` generation.
- **No Artificial Population Ceilings:** All scene tables size from actual demand; no entity, connection, target, or goal cap exists beyond checked array representability and available memory.

---

<a id="generic-compilation-model"></a>
<a id="optimization-options"></a>
## 3. Atomic 6-Step Compile-at-Run Transaction & Goals

Pressing **Run** triggers one deterministic, non-mutating compilation pass spanning `WorkshopSceneCompiler`, `WorkshopPhysicsCompiler`, `WorkshopSupplyCompiler`, `WorkshopActivationCompiler`, and `MechanicalLinkCompiler`. The compiler emits version-free FlatBuffers installation records (`schemas/workshop_wire.fbs` `CompiledScene`, `ENGINE-WIRE-ABI`), packs shared-memory 64-byte-aligned SoA simulation tables (`ENGINE-SOA-SIMD`, `ENGINE-WASM-THREADS`), and registers Animation descriptors and GPU instanced batch keys:

1. **Decode & Pre-Validate Construction:** Validate schema structure, finite `f32` parameter/choice bounds, non-excluded option tuples, declared Run duration (over `0 s` and up to `300 s`, `ENGINE-RUN-LENGTH`; every level, save and wire message states it and is refused without it, and `30 s` is only the starting value of a new construction; goal/hold deadlines must fit within it), SI units, difficulty profile admission, and interpenetration constraints before touching live worker state.
2. **Resolve Monotonic Local Identities & Anchors:** Expand instances deterministically (`entity/member → connection → capability → observable → target/property`), resolving parameter-bound frames/parts/values, explicit handles (`RunControlLane`, joint endpoint, `DrivenSurface` carrier/collider/source binding, `Loc_Port_<Id>`, `RopeGuideId`, `ConnectionMaterial`, `TargetMask` / `TargetSelector`, sole visual writer), and body `Owner`. Dangling, duplicate, or foreign references reject atomically.
3. **Build Transitive Multi-Domain Closure:** Compile active graphs per domain in explicit capability order:
   - `WorkshopSupplyCompiler` → `CompiledSupplyGraph` (reachability + N-input boolean nodes over sources/switches/gates/consumers),
   - `WorkshopActivationCompiler` → topological `ActivationNetwork` DAG (enforcing monotone vs nonmonotone cycle rules),
   - `MechanicalLinkCompiler` & `WorkshopPhysicsCompiler` → SoA bodies, colliders (plus inactive fracture fragments), materials, joints, drives, solid strand colliders, tensile spans, transmissions, force regions, indexed sensors/observers, contact works, and fluid/gas/optical/acoustic/thermal/radiation/granular/treatment declarations.
4. **Size Shared-Memory SoA Tables & Rings:** Pack compiled capabilities into contiguous island-friendly SoA arrays inside shared WASM linear memory (`WasmEnableThreads`), derive the tick ring's depth ([Worker Transport §6](worker-transport-and-lifecycle.md#history-capacity-and-unchanged-ceilings)), size `EventRing` defaults (`32` slots), and compute batch layouts grouped by `(Mesh, Material)` (`ENGINE-INSTANCED-RENDERING`).
5. **Emit Dispatch & Binding Plans:** Bind solver passes solely by typed capability discriminant, shape kind, and domain port—never part identity. Register sealed `BindingDescriptorId` (`SHA256`) descriptors and initial committed states on the Animation worker (`FeedbackKind 1–12`).
6. **Commit Unilaterally (`Install`, `ENGINE-ONE-WAY-INSTALL`):** Physics commits the new epoch and begins stepping without waiting on animation or renderer receipts; consumers adopt the newest epoch cleanly on arrival, displaying committed-state bindings from their first committed sample. Compilation failures return a typed `WorkshopRejection` without corrupting prior state.

### Multi-Condition Goal Evaluator (`WorkshopGoalEvaluator`, `ENGINE-GOALS`)
Levels declare an `all-of` list of typed goal conditions evaluated statelessly over committed `WorkshopRead` state and `EventRing` occurrences (including quantity/travel observers, count windows, holds, protected end-states, and ordered `ActivatedAfter`/`SuppliedAfter` pairs with explicit `(owner, SignalNodeId)` source and target selectors). Goals read committed simulation state—never presentation—and expose structured progress on the observation port.

### Capability Maturity Enforcement
Every element capability composes across three explicit states tracked in [Source Composition Map](../planning/general-engine-element-map.md):
- **Architectural route:** Expressible in shared declaration schema.
- **Frozen model:** Governing equations, parameters, and acceptance tolerances settled ([decisions.md](../planning/invest/decisions.md)).
- **Qualified support:** Proven in the WASM SIMD solver with zero unisolated code.
Attempting to compile an unresolved model rejects atomically—never falling back to per-element code.

---

## 4. Exact Reset & Construction-Only Save/Load

1. **Run Capture & Bit-Exact Reset:** `Run` freezes the authored Machine Graph snapshot in host memory, compiles the execution world, and starts at tick `0` with the same world generation while advancing revision. Pressing **Reset** halts runtime ticks, discards transient solver/worker state (restoring fractured fragments/cut strands/stores/surface treatments), cancels pending cosmetic tracks, advances world generation, and restores the exact pre-Run Machine Graph (`f32` bits, parameters, choices, materials, sliders, switches, typed connections).
2. **Construction-Only `Save`:** `Save` is admitted **only in acknowledged `Building` state** and rejected during `Running`, `Paused`, `Completed`, or `Faulted`. `WorkshopSaveCodec` persists exact canonical construction (allocator high-water mark, immutable typed `PartId` instances, `Cell`/`Local`/`Rotation` `f32` bits, parameter/choice indices, connection materials, assembly joints, puzzle ID, Run length, difficulty profile, inventory, and typed goal condition list) into the `(authoring)` `SavedConstruction` tables inside the single FlatBuffers schema (`schemas/workshop_wire.fbs`)—never saving mid-Run runtime velocities or poses.
3. **Transactional `Load`:** Generated `flatc` codecs (`schemas/workshop_wire.fbs`) validate FlatBuffers framing, `CCWS` root identifier, unknown fields (derived directly from generated table accessors), zero padding, finite ranges, non-excluded option tuples, bundle `PartId` / `ConnectionMaterial` resolution, and port compatibility before touching live state. Replaced storage updates atomically; malformed or unsupported inputs reject explicitly (`WorkshopSaveRejection`) with zero format migration.

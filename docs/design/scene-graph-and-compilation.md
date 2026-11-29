# Logical Machine Graph & Atomic Run Compilation

This document specifies **how the Main Thread manages editable constructions, validates connections, persists version-free saves, and atomically compiles the Logical Scene / Machine Graph into the Physics & Animation execution graphs** at **Run**.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Main-thread authoring model (`WorkshopConstruction`, `WorkshopGenericInstance`, `MachinePart`, `WorkshopConnections`, Blueprints) and edit invariants.
> - **Level 2 (§2):** Stable monotonic `DocumentId` / `GpuBodyId` identities, `CellScale = 2^-4 m` coordinates, body `Owner` metadata, & `I64` world generations.
> - **Level 3 (§3):** The 6-step deterministic Compile-at-Run transaction (`WorkshopSceneCompiler` & downstream compilers) and capability maturity states.
> - **Level 4 (§4):** Canonical Reset and Construction-Only Save/Load rules (`WorkshopSaveCodec`, `schemas/workshop_wire.fbs`).

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Element Packages & Bundles](element-packages-and-bundles.md), [Physics Core](physics-core-and-soa.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md).

---

## 1. Main-Thread Logical Machine Graph

During **Building** mode, the browser host (`CuriousContraptions` / `CuriousContraptions.web`) manipulates a high-level relational graph built exclusively from `PartRegistry` definitions (`WorkshopGenericInstance` / `MachinePart` instances + typed port connections `WorkshopConnection`). Zero solver arrays, contact manifolds, or GPU vertex buffers live inside authoring entities.

- **Hierarchical Components & Articulation:** Placed parts expose a base rigid/static body (`Body = 0`) and zero or more articulated child bodies defined in `.tscn` subtrees (`SceneBodies[Body].Root`) with independent base/moving joint frames (`FrameA`, `FrameB`) and initial scalar coordinates.
- **Canonical Quantized Spatial Grid (`CellOrigin` + `LocalPosition`):** Placements store integer cell indices `CellOrigin` (`I32×3` in $[-1024, 1024]$ at `CellScale.Metres = -4`, i.e., $1/16\text{ m}$ per cell) paired with `LocalPosition` (`f32×3` in $[-0.5, 0.5)$, clamping upper bound $+1024$ to $0.0$) and unit `CanonicalRotation` quaternions:
  $$\mathbf{p}_{\text{world}} = \frac{\mathbf{Cell} + \mathbf{Local}}{16.0}\text{ m} \quad \in [-64, +64]\text{ m}$$
  This preserves uniform sub-millimetre mantissa resolution across the entire $128\text{ m}$ workbench envelope.
- **Reusable Blueprints & Sandbox Tools:** Multi-selection assemblies package placed parts and internal valid typed connections into reusable blueprints with fresh monotonic IDs on instantiation and exposed external ports, keeping demonstrated puzzle solutions strictly separate from playable puzzle definitions.
- **Building Edits & Initial Overlap Rejection:** `Create`, `Replace`, `Move`, `Remove`, `Connect`, `Disconnect` run only in `Building` mode inside atomic undoable steps. Initial interpenetration between dynamic payloads or hollow fixtures (`0.1 mm` placement tolerance) rejects with `InvalidConstruction`.

---

<a id="stable-identities-and-construction"></a>
## 2. Stable Identities, Ownership & Deterministic Order

- **Document & Monotonic Allocator:** Every construction owns a nonzero 128-bit `DocumentId` and a transactional monotonically increasing `U64` identity allocator shared across entities, bodies, colliders, joints, connections, capabilities, observables, targets, and goals. Deleted IDs are never reissued; failed edit or compile candidates roll back allocator state identically.
- **Explicit Body `Owner` Metadata:** Every compiled physical body declares a required typed `Owner` referring directly to a self-owned root body (standalone environment bodies own themselves; listed package roots are self-owned, and owned children name a listed package root). Missing, zero, duplicate, or non-root ownership refuses atomically. Constraint edges never establish ownership: legal cyclic/redundant guides never grant foreign frame, hinge, collider, or observer references.
- **Explicit Member & Guide Keys:** Declarations address sub-parts via stable `U32` member keys—never array indices, Godot scene paths, object hashes, or display strings. Tensile junctions carry explicit `RopeGuideId` identities verified against declared body/geometry and unique route use.
- **Registry Handshakes & World Generations:** Bundle, geometry, and puzzle registries carry `U64` keys verified by `SHA256` digests. Simulation sessions carry 128 nonzero bits (`RuntimeSessionId`). Positive signed `I64` world/query generations ($\le \text{I64.MaxValue}$) qualify installed IDs (Reset and Load advance world generation, invalidating stale work); Animation maintains its own independent positive `U64` generation.
- **No Artificial Population Ceilings:** All scene tables size from actual demand; no entity, connection, target, or goal cap exists beyond checked array representability and available memory.

---

<a id="generic-compilation-model"></a>
<a id="optimization-options"></a>
## 3. Atomic 6-Step Compile-at-Run Transaction

Pressing **Run** triggers one deterministic, non-mutating compilation pass spanning `WorkshopSceneCompiler`, `WorkshopPhysicsCompiler`, `WorkshopSupplyCompiler`, `WorkshopActivationCompiler`, and `MechanicalLinkCompiler`. The compiler emits contiguous, version-free binary ABI buffers ([PhysicsGpuAbi](physics-core-and-soa.md#precision-status)) plus Animation target bindings ([Animation Engine](animation-and-rendering.md)):

1. **Decode & Pre-Validate Construction:** Validate schema structure, finite `f32` parameter bounds, enum tags, SI units, difficulty profile admission, and interpenetration constraints before touching live worker state.
2. **Resolve Monotonic Local Identities & Anchors:** Expand instances deterministically (`entity/member → connection → capability → observable → target/property`), allocating sequential slots and resolving every explicit handle (`RunControlLane`, joint endpoint, `DrivenSurface` carrier/collider/source binding, `Loc_Port_<Id>`, `RopeGuideId`, `TargetSelector`, sole visual writer) and body `Owner`. Dangling, duplicate, or foreign references reject atomically.
3. **Build Transitive Multi-Domain Closure:** Compile active graphs per domain in explicit capability order:
   - `WorkshopSupplyCompiler` → `CompiledSupplyGraph` (reachability + MNA sources/switches/gates/consumers),
   - `WorkshopActivationCompiler` → topological `ActivationNetwork` DAG (rejecting cyclic unbuffered loops),
   - `MechanicalLinkCompiler` & `WorkshopPhysicsCompiler` → bodies, colliders, materials, joints, drives, tensile spans, transmissions, force regions, sensors, contact works, and fluid/gas/optical/acoustic/thermal/radiation declarations.
4. **Pack Contiguous ABI & Runtime Buffers:** Size all compiled world tables exactly to logical scene populations (`PhysicsWorldLayout`) and pre-size demand-grown worker ring capacities (`WorkshopPoseRing`, `EventRing`) prior to commit.
5. **Emit Dispatch & Binding Plans:** Bind solver passes solely by typed capability discriminant, shape kind, and domain port—never part identity. Register immutable presentation targets on the Animation worker (`WorkshopDeclaredPresentation`).
6. **Commit Atomically (`Install`):** Publish the new world generation only if every stage succeeds cleanly. Any compilation failure returns a typed `WorkshopRejection` without corrupting the active construction or prior world state.

### Capability Maturity Enforcement
Every element capability composes across three explicit states tracked in [Source Composition Map](../planning/general-engine-element-map.md):
- **Architectural route:** Expressible in shared declaration schema.
- **Frozen model:** Governing equations, parameters, and acceptance tolerances settled ([decisions.md](../planning/invest/decisions.md)).
- **Qualified support:** Proven in the WASM SIMD solver with zero unisolated code.
Attempting to compile an unresolved model rejects atomically—never falling back to per-element code.

---

## 4. Exact Reset & Construction-Only Save/Load

1. **Run Capture & Bit-Exact Reset:** `Run` freezes the authored Machine Graph snapshot in host memory, compiles the execution world, and starts at tick `0` with the same world generation while advancing revision. Pressing **Reset** halts runtime ticks, discards transient solver/worker state, cancels pending cosmetic tracks, advances world generation, and restores the exact pre-Run Machine Graph (`f32` bits, parameters, sliders, switches, typed connections).
2. **Construction-Only `Save`:** `Save` is admitted **only in acknowledged `Building` state** and rejected during `Running`, `Paused`, `Completed`, or `Faulted`. `WorkshopSaveCodec` persists exact canonical construction (allocator high-water mark, immutable typed `PartId` instances, `Cell`/`Local`/`Rotation` `f32` bits, parameter values, connections, puzzle ID, difficulty profile, inventory, and typed goal predicates) into the `(authoring)` `SavedConstruction` tables inside the single FlatBuffers schema (`schemas/workshop_wire.fbs`)—never saving mid-Run runtime velocities or poses.
3. **Transactional `Load`:** `WorkshopAuthoringFlatBuffers` validates FlatBuffers framing, `CCWS` root identifier, zero padding, finite ranges, bundle `PartId` resolution, and port compatibility before touching live state. Replaced storage updates atomically (either complete previous bytes or complete new bytes). Incompatible or malformed inputs reject explicitly (`WorkshopSaveRejection`) with zero format migration.

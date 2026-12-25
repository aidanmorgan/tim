# Data-Driven 60 Hz Animation Engine & Instanced GPU Rendering

Visual presentation executes strictly downstream of simulation through **one coherent 3-channel model feeding universal WebGL 2 (`drawElementsInstanced`) and WebGPU (`drawIndexed`) GPU-instanced draw batches** (`ENGINE-INSTANCED-RENDERING`), enforcing **one writer per visual property** and **unilateral non-blocking simulation flow** (`ENGINE-ONE-WAY-INSTALL`). Nothing in animation or rendering feeds back into physical state or introduces per-element update scripts.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Strictly partitioned 3-channel display architecture + GPU instanced batch submission.
> - **Level 2 (§2–§3):** Package `PresentationBinding` declarations, browser sealed descriptor registry (`BindingDescriptorId` `1–9`), `FeedbackKind 1–12`, `UniformScale` axis mapping, & `AnimationBatch` evaluators.
> - **Level 3 (§4–§5):** Acoustic `Wavefront` present-once lifecycle, monotonic `AnimationInstanceId` incarnation atomicity, & GPU batch packing.
> - **Level 4 (§6–§7):** Event-ring one-shot cues, UI bindings (`Hint` / `Goal`), & single-schema batched output protocol (`schemas/workshop_wire.fbs`).

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md), [Visual & UX Design](visual-and-ux-design.md).

---

## 1. Three Disjoint Presentation Channels → Universal GPU Instanced Pipeline

To guarantee zero ambiguity and zero competing writers, every rendered visual property obtains its state from **exactly one** of these mutually exclusive channels:

| Channel | Data Source & Cadence | What It Owns | Canonical Mechanism |
| :--- | :--- | :--- | :--- |
| **1. Real-Time Dynamic Spatial Motion** | Bodies and motion of the later of the two tick-ring records around the page's [playhead](worker-transport-and-lifecycle.md#playhead) | World transform & velocity of moving rigid bodies, plus articulated wire/belt/chain/rope/hose endpoints (`SocketWorld`) | Linear position + shortest-arc quaternion Slerp at the playhead directly into GPU instance buffers (zero heap allocation) |
| **2. Committed State Visual Properties** | `WorkshopRead` of the record at the playhead (`PhysicsPresentationRead`) | Direct stateless properties (`6 CommittedRotation`, `7 CommittedColour`, `8 PhysicalPose` preserving anisotropic scale, coordinate travel, `CommittedActuatorState` via explicit `StateValues`, compliant membrane sag heightfields) | Direct GPU instance buffer / material update at display tick (first committed sample drawn immediately on epoch adoption, never zero-input defaults) |
| **3. Time-Evolving Cosmetic Animation** | Parallel **60 Hz** `AnimationWorker` (`AnimationBatch` + every tick of the ring in its order + `EventRing` cursor) | Stateful `Clip`, `ExponentialFollow`, `Impulses`, and `Oscillation` evaluators; `UniformScale` → `ScaleX`/`Y`/`Z`; `CommittedOscillatorPhase` + `SineCyclesToUnit`/`Wrap`; one-shot cues; `Wavefront` (`9`); `Hint`/`Goal` UI fades (`1–5`) | Single batched shared output table per pulse (`schemas/workshop_wire.fbs`) → sole visual writer |

All three channels feed the main-thread **Rendering Graph**, assembling **one shared GPU-instanced batch pipeline** grouped by compiled `(Mesh, Material)` declarations (`gl.drawElementsInstanced` in WebGL 2 and `renderPass.drawIndexed` in WebGPU; batch count equals unique mesh/material pairs regardless of body count). Zero compute shaders, `shader-f16`, synchronous GPU readbacks (`mapAsync`), or per-body Godot node transform loops exist. Autonomous UI tracks continue on the Animation worker's own elapsed time during `Pause` while world cosmetics follow committed world time.

---

## 2. Package Declarations & Browser Sealed Descriptor Registry

Every element declares visual bindings purely as data (`PresentationBinding` in `elements/<Name>/`) mapped into an immutable browser-owned descriptor table:

### 2.1 Sealed Descriptor Registry (`BindingDescriptorId`)
- **`BindingDescriptorId`:** Nonzero monotonic `U64` sealed by `SHA256` per world/UI generation. Scene objects and node paths remain strictly inside the Browser registry; Simulation echoes opaque `(descriptorId, sha256)` pairs and Animation retains `(descriptorId, hash)` for validation.
- **Canonical Prefix:** `DescriptorKind`, `TargetKind` (`Spatial = 1`, `Canvas = 2`, `Material = 3`, `WavefrontGroup = 4`), `Removal` (`RestoreBaseline = 1`, `Detach = 2`), baseline `Affine`, baseline `RGBA`, baseline `Visible`, `AlphaEnabled`, and payload length.

| Tag & `DescriptorKind` | Payload & Target | Scope & Sole-Writer Invariant |
| :--- | :--- | :--- |
| `1 CosmeticTransform` | `rotationAxis`, `translationAxis`, or scalar `AnimationProperty.UniformScale` mapped to declared `PresentationProperty.UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ` in presenter | `Spatial`; cosmetic rotation/translation/scale offsets only |
| `2 BlendColour` | `from RGBA`, `to RGBA` | `Canvas`/`Material`; scalar blend + optional independent alpha |
| `3 RgbFollow` | RGB channel bindings | `Canvas`/`Material`; 3 RGB lanes + optional opacity (excludes `BlendColour`) |
| `4 Opacity` | Alpha fade channel | `Canvas`/`Material`; alpha only (`AlphaEnabled = true`), preserves baseline RGB |
| `5 ScalarExtent` | `axis`, `anchor f32`, `minimumScale f32`, `initialFraction f32` | `Spatial`; exclusive extent transform + visibility |
| `6 CommittedRotation` | `axis` | `Spatial`; exclusive committed-read rotation |
| `7 CommittedColour` | Direct committed color state | `Canvas`/`Material`; exclusive RGBA (excludes animation colour writers) |
| `8 PhysicalPose` | `referenceKind`, `referenceBodyId U64`, `referenceOffset`, `readSpace`, `mapKind`, baseline `Pose` & `Affine` | `Spatial`; exclusive transform preserving anisotropic scale |
| `9 Wavefront` | `pattern` (`Cone`/`Omni`), `minimumDistance`, `initialRadius`, `radiusPerDistance`, `thickness`, `opacity`, `response`, `capacity` | `WavefrontGroup`; GPU-instanced translucent ring group |

### 2.2 Feedback Channels (`FeedbackKind 1–12`), Value Mappings & `AnimationBatch` Evaluators
- **Twelve Feedback Channels (`FeedbackKind`):**
  1. `Autonomous` (UI/idle ambient tracks on elapsed time),
  2. `OwnerActive` (`Boolean ObservableId`),
  3. `CounterThreshold` (`PulseCount` scalar threshold),
  4. `ElectricalInput` (`Boolean` supply state),
  5. `ScalarThreshold` (`ObservableId`, `QuantityUnit`, `threshold f32`),
  6. `BooleanObservation` (`ObservableId`),
  7. `ScalarMap` (`ObservableId`, linear/`SineCycle`/`Wrap` pitch),
  8. `RelativeAngularVelocity` (`BodyId`, `referenceBodyId`, axis, direction),
  9. `Occurrence` (`EventStreamId`, source `CapabilityId`),
  10. `SpectralChannel` (`3 RGB ObservableIds` + `inactive RGBA`),
  11. `ColourFollow` (`Boolean ObservableId`),
  12. `WavefrontDistance` (acoustic occurrence lifecycle).
- **Composable Value Mappings & Sole Writer:** Bindings resolve explicit `(logical owner, SignalNodeId)` or coordinate handles (applicable identically to `Revolute` and `Prismatic`, including `Wrap` pitch repeats) and apply one map (`Identity`, `SineCyclesToUnit`, explicit `StateValues` e.g. `Unpowered`/`Powered`/`Blocked`, `ClampToEndpoints`, `Wrap` or `Normalize`) prior to evaluator execution. `Wrap` and `Normalize` read one declared input range whose low is strictly below its high (an empty or reversed range is refused): `Wrap` takes the fractional position within the range, so its width is the pitch, and `Normalize` clamps that position to 0..1; both then interpolate the binding's endpoints (planning input OO12; ENGINE-CAPABILITY-INSTANCES D18, 21 December 2026). `(TargetNode, PresentationProperty)` enforces **at most one writer**; conflicting registrations fail atomically, and `RestoreBaseline` restores exact pre-Run baselines on `Reset`/`Remove`.
- **Parallel 60 Hz `AnimationBatch` Evaluators:** Evaluates demand-grown contiguous `Slot` arrays (zero steady-state allocations) across shared `Clip`, `ExponentialFollow`, `Impulses` (`Replace`, `SaturatingSum`, `Maximum`, `HyperbolicTangentSum`), `Oscillation`, and occurrence `Wavefront` evaluators.

---

## 3. Universal GPU Instancing (`ENGINE-INSTANCED-RENDERING`) & Batch Invariants

- **Single Instanced Draw Path:** Every presented body compiles from its package `.tscn` visual mesh + material into GPU instance batches keyed by `(Mesh, Material)` (including single-instance batches, with zero fallback per-node transforms).
- **Zero Per-Frame Allocations:** Each display frame reads the later of the two records around the playhead from the tick ring, of the earlier one only the states without a between, and the newest batched animation output table that is not later than the playhead, evaluates linear/Slerp interpolation, and updates typed per-instance transform & material attribute buffers directly—so per-instance colour/scale/opacity bindings stay in the same batch without splitting draw calls.
- **Instanced Connection Strands:** Solid (`Rope`, `Drive belt`, `Drive chain`, `Hose`) and non-solid (`ThinWire`, `ThinString`, `Mechanical link`) strands render as instanced segment meshes oriented from committed `SocketWorld` endpoints at matching physical length. Unkeyable visible meshes fail Run admission atomically.
- **A Picture Only on Change:** Input, camera, animation and labels advance in every screen frame. A picture is drawn only when something was written to the rendering server since the last one (`application/run/low_processor_mode`). That server alone decides; no part and no screen asks for a picture. Code that writes in every frame compares first and leaves an equal value unwritten, and its comparison covers everything that its picture is made from.
- **One Mesh for Dashed Lines:** The dashed outlines on the bench and on the walls are one vertex-coloured line mesh for all resting parts, and a second one for the part in hand, which changes at every step of a drag. What is dashed is data: lines with a colour.

---

## 4. Acoustic `Wavefront` Present-Once Lifecycle

Wavefronts use `FeedbackKind.WavefrontDistance = 12` driving `DescriptorKind.Wavefront = 9` from immutable `EventRing` acoustic payloads `(origin, direction, strength, tone)`:
- Evaluates $\mathbf{p}_{\text{center}} = \mathbf{o} + \hat{\mathbf{d}}\,d$, $\text{radius} = r_0 + d \cdot r_{\text{scale}}$, and $\alpha = \alpha_0 \cdot (\text{Strength} ? s : 1) \cdot (1 - d/8)$, visible iff $d_{\min} \le d < 8\text{ m}$ at $12\text{ m/s}$ (`Duration = 8/12 s`).
- Animation holds at $d_{\min}$ until Browser renders a visible sample and sends cosmetic `AnimationAction.Presented` `(worldGeneration, stream, eventSequence)`, after which propagation completes cleanly to `8 m` (hidden) and releases the ring group. Hidden or throttled browsers never drop unseen waves, and this cosmetic receipt lives strictly on the **Browser ↔ Animation** boundary without blocking physics (`ENGINE-ONE-WAY-INSTALL`).

---

## 5. Sample Incarnation & Atomic Activation

Browser assigns strictly monotonically increasing `AnimationInstanceId` values per animation generation (burning rejected IDs so delayed traffic cannot alias slots). Multi-channel RGB groups reserve and activate atomically. Envelopes validate `(session, animationGeneration, activeInstanceId, target, property, descriptorId, sha256)` sorted by instance ID with monotonic pulse sequence; stale/mismatched/duplicate records reject atomically before scene application. Adopting a new physics epoch immediately samples the current committed state cleanly (no zero-input flash).

---

<a id="one-shot-cues-and-ui-bindings"></a>
## 6. One-Shot Event-Ring Cues & UI Bindings

- **Package Event Cues (`PresentationDriver.Event`):** Bind capability-scoped `SimulationEventKind` records and magnitude filters (`SmoothStep + Replace`, `SmoothStep + HoldFirst` or `SineSquaredPulse + SaturatingSum`). A `Replace` cue restarts from its first value at every event; a `HoldFirst` cue plays for the first event of a Run, holds its end value and ignores later events until `Reset`, as a goal's captured colour does. At the start of each Animation `Service` turn, `event-ring-cursor.js` passes new whole records directly into `WorkshopDeclaredPresentation.AcceptEvents`, launching cues from physical `EventTime` (`AnimationBatch`). `Run`/`Reset` restore rest states; `Pause`/`Resume`/`Step`/cadence changes preserve active cursors.
- **Target Identity Ranges:** `1` = `Hint` (`WorkshopUiBinding`), `2` = `Goal` (`WorkshopGoalWake`), `5·2³² + index` = package bindings (the compiled scene's `Presentation`). `AnimationTargets` is the one table both the main thread and the Animation worker read: every fixed UI target lies below the package base, and that boundary alone routes a control or an output.
- **UI Bindings (`WorkshopUiBinding`):** Sole opacity writer driving `Hint` / `Goal` fades via coalesced `IWorkshopClient` controls.

---

## 7. Single-Schema Batched Animation Protocol (`schemas/workshop_wire.fbs`)

All Animation control messages (register/remove/set/UI/`Presented`), shared descriptor seals, and **the single per-pulse batched output table** (`AnimationOutputBatch`) are defined once in version-free `schemas/workshop_wire.fbs` and generated for C# and TypeScript via pinned `flatc` (`25.2.10`) (`ENGINE-WIRE-ABI`). Animation publishes **one shared output table per 60 Hz pulse** for all active targets simultaneously (eliminating per-target `postMessage` round-trips), validating nonzero generation, finite ranges (`Duration` $\in (0, 30]$, `EventPhase` $\in [-2048, 2048)$), and exact descriptor hashes atomically in `engine/presentation/Animation*.cs`.

# Data-Driven 60 Hz Animation Engine & Instanced GPU Rendering

Visual presentation executes strictly downstream of simulation through **one coherent 3-channel model converging on WebGL 2 (`gl_compatibility`) today and universal WebGL 2 / WebGPU GPU instanced draw batches (`ENGINE-INSTANCED-RENDERING` target)**, enforcing **one writer per visual property**. Nothing in animation or rendering writes back into physical state or introduces per-element update scripts.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Strictly partitioned 3-channel display architecture + GPU instanced batch submission.
> - **Level 2 (§2–§3):** Browser sealed descriptor registry (`BindingDescriptorId` `1–9`), `UniformScale` / axis mapping, & Feedback channels (`FeedbackKind` `1–12`).
> - **Level 3 (§4–§5):** Acoustic `Wavefront` present-once lifecycle and sample incarnation / envelope atomicity.
> - **Level 4 (§6–§7):** Event-ring one-shot cues, UI bindings, and the exact 144-byte `WorkshopAnimationWire` ABI.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md), [Visual & UX Design](visual-and-ux-design.md).

---

## 1. Three Disjoint Presentation Channels → GPU Instanced Pipeline

To guarantee zero ambiguity and zero competing code paths, every rendered visual element obtains its state from **exactly one** of these mutually exclusive channels:

| Channel | Data Source & Cadence | What It Owns | Target Mechanism |
| :--- | :--- | :--- | :--- |
| **1. Real-Time Dynamic Spatial Motion** | `SharedArrayBuffer` `WorkshopPoseRing` (target direct feed `ENGINE-WIRE-ABI`; today committed read pose history) | World transform & velocity of moving rigid bodies, plus articulated wire/belt/rope/hose endpoints (`SocketWorld`, keyed by `GuidePort` → `RopeGuideId`) | Display-clock linear + shortest-arc Slerp interpolation |
| **2. Committed State Visual Properties** | `WorkshopRead` snapshot (`PhysicsPresentationRead`) | Stateless continuous/enum physical properties (`Descriptor 6 CommittedRotation`, `7 CommittedColour`, `8 PhysicalPose`, `SceneScalarRotation`, `SceneScalarExtent`, `TimerColour`, `SceneEnumRotation`, `SceneEnumColour`, treadmill/deflection offsets, `CommittedActuatorState` via `ActuatorStateValues`) | Direct property application at display tick (no worker state) |
| **3. Time-Evolving Cosmetic Animation** | Parallel **60 Hz** `AnimationWorker` (`AnimationBatch` + `EventRing` cursor) | Stateful curves, `UniformScale` → `ScaleX/Y/Z` bindings, `CommittedOscillatorPhase` + `Identity`/`SineCyclesToUnit` value mappings, one-shot `Impulse` cues, acoustic `Wavefront` (`Descriptor 9`), and `Hint`/`Goal` UI fades (`Descriptors 1–5`) | `WorkshopAnimationWire` (`144 B`) → sole visual writer |

All three channels feed the main-thread **Rendering Graph**, rendering today via WebGL 2 and converging on **universal WebGL 2 / WebGPU instanced draw batches** grouped by `(MeshID, PipelineID)` (`ENGINE-INSTANCED-RENDERING`). No compute shaders, `shader-f16`, GPU readbacks (`mapAsync`), or browser CPU physics loops exist; autonomous UI tracks continue on master clock during `Pause` while world cosmetics follow committed world time.

---

## 2. Browser-Owned Sealed Descriptor Registry

- **`BindingDescriptorId`:** Nonzero monotonic `U64` sealed by `SHA256` per world/UI generation. Godot objects and node paths stay strictly inside the Browser registry; Simulation echoes opaque `(descriptorId, sha256)` pairs and Animation retains `(descriptorId, hash)` for validation.
- **Canonical Prefix:** `DescriptorKind E`, `TargetKind E` (`Spatial = 1`, `Canvas = 2`, `Material = 3`, `WavefrontGroup = 4`), `Removal E` (`RestoreBaseline = 1`, `Detach = 2`), `baseline Affine`, `baseline RGBA`, `baseline visible B`, `alpha-enabled B`, `payload length U32`.

### 2.1 Descriptor Kinds, Value Maps & Sole-Writer Mutual Exclusion
| Tag & Kind | Payload | Scope & Sole Writer Invariant |
| :--- | :--- | :--- |
| `1 CosmeticTransform` | `rotationAxis E`, `translationAxis E` (or single scalar `AnimationProperty.UniformScale` applied to `PresentationProperty.UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ` by presenter) | `Spatial`; cosmetic rotation/translation/scale offsets only |
| `2 BlendColour` | `from RGBA`, `to RGBA` | `Canvas`/`Material`; scalar blend + optional independent alpha |
| `3 RgbFollow` | `0` | `Canvas`/`Material`; 3 RGB lanes + optional opacity (excludes `BlendColour`) |
| `4 Opacity` | `0` | `Canvas`/`Material`; alpha only (`alpha-enabled = true`), preserves baseline RGB |
| `5 ScalarExtent` | `axis E`, `anchor f32`, `minimumScale f32`, `initialFraction f32` | `Spatial`; exclusive transform + visibility |
| `6 CommittedRotation` | `axis E` | `Spatial`; exclusive transform (`WorkshopRead`) |
| `7 CommittedColour` | `0` | `Canvas`/`Material`; exclusive RGBA (excludes animation colour writers) |
| `8 PhysicalPose` | `referenceKind E`, `referenceBodyId U64`, `referenceOffset`, `readSpace E`, `mapKind E`, baseline `Pose` & `Affine` | `Spatial`; exclusive transform preserving anisotropic scale (`WorkshopRead`) |
| `9 Wavefront` | `pattern E`, `minimumDistance`, `initialRadius`, `radiusPerDistance`, `thickness`, `opacity`, `response E`, `capacity` | `WavefrontGroup`; Browser owns GPU ring/mesh/material pool |

**Composable Source & Value Mapping (`9A.46i` / `S5c`):** Bindings select an exact `(logical owner, SignalNodeId)` or driven coordinate (never inferred from cosmetic ordinal) and apply one explicit value mapping (`Identity` or `SineCyclesToUnit`, restricted to dimensionless normalized sources like `CommittedOscillatorPhase` or timer progress) prior to endpoint scaling/evaluator execution. `CommittedActuatorState` maps `Unpowered`/`Powered`/`Blocked` via explicit `ActuatorStateValues` (never implicit middle sentinels). `RestoreBaseline` restores exact pre-Run transforms/colours/visibility on `Reset`/`Remove`.

---

## 3. Feedback Channels & Direct Committed Mappings

| Tag & Kind | Payload & Purpose |
| :--- | :--- |
| `1 Autonomous` | `0`; continuous master-clock UI and idle ambient tracks |
| `2 OwnerActive` | `Boolean ObservableId U64`, `drive E` (`StartStop`, `Endpoint`) |
| `3 CounterThreshold` | `scalar ObservableId`, `positive threshold U32`, `drive E` |
| `4 ElectricalInput` | `Boolean ObservableId`, `drive E` |
| `5 ScalarThreshold` | `ObservableId`, `QuantityUnit E`, `threshold f32`, `drive E` |
| `6 BooleanObservation` | `ObservableId`, `drive E` |
| `7 ScalarMap` | `ObservableId`, `QuantityUnit E`, `inputFrom`, `inputTo`, `mapping E` (`Linear`, `SineCycle`) |
| `8 RelativeAngularVelocity` | `BodyId`, `referenceBodyId`, `sourceAxis E`, `direction E` (Animation integrates cosmetic wheel/blade spin) |
| `9 Occurrence` | `EventStreamId`, `source CapabilityId`, `direction E` |
| `10 SpectralChannel` | 3 RGB `ObservableIds` (24 B), `ownerActive Boolean ObservableId`, `inactive RGBA`, `channel E` |
| `11 ColourFollow` | `Boolean ObservableId` |

Ranges (`InputTo > InputFrom`) and spectral fluxes validate finite nonnegative inputs (`GameOpticalPower`).

---

## 4. `Wavefront` Occurrence Binding & Present-Once Lifecycle

Wavefronts use `AnimationProperty.PropagationDistance = 9` driving Descriptor `9`:
- Evaluates `coneCenter = origin + direction * d`, `radius = initialRadius + d * radiusPerDistance`, `alpha = opacity * (Strength ? strength : 1) * (1 - d/8)`, visible iff `minimumDistance <= d < 8` from immutable `EventRing` payload `(origin, direction, strength, tone)`.
- Registers an Animation-owned `Clip` (`0 → 8` over `8/12 s`, `FeedbackKind.WavefrontDistance = 12`). Until Browser applies a visible frame and returns `AnimationAction.Presented = 12`, Animation holds `minimumDistance` so stalled/hidden views never swallow emitted waves invisibly; upon `Presented`, propagation completes at `12 m/s` and releases the ring group cleanly.

---

## 5. Sample Incarnation, Ordering & Atomic Activation

Browser assigns strictly increasing `AnimationInstanceId` per generation (burning IDs on rejected allocations so delayed traffic cannot alias slots). Multi-channel RGB groups register atomically. Sample envelopes validate `(session, animationGeneration, activeInstanceId, target/property, descriptorId/hash)` sorted monotonically; conflicting writers reject the entire envelope atomically.

---

<a id="one-shot-cues-and-ui-bindings"></a>
## 6. One-Shot Event-Ring Cues & UI Bindings

- **Package Event Cues (`PresentationDriver.Event`):** Name capability-scoped `SimulationEventKind` triggers (`SmoothStep + Replace` or `SineSquaredPulse + SaturatingSum`). At the start of each Animation `Service` turn, `event-ring-cursor.js` passes records directly to `WorkshopDeclaredPresentation.AcceptEvents`, launching cues from `EventTime` (`AnimationBatch.StartAtOccurrence`). `Run`/`Reset` restore rest states cleanly; `Pause`/`Resume`/`Step`/cadence changes preserve active cursors.
- **Target Identity Ranges:** `1` = `Hint`, `5·2³² + index` = package bindings (`WorkshopDeclaredPresentation.Targets`), `2⁶⁴ - 1` = `Goal` (`WorkshopGoalWake`).
- **UI Bindings (`WorkshopUiBinding`):** Sole `Modulate` writer driving `Hint` / `Goal` opacities via coalesced `IWorkshopClient.ControlUi` and printing `CCGOAL_SOLVED <epoch>` once on goal solve.

---

## 7. Animation Binary ABI (`WorkshopAnimationWire`, 144 Bytes)

Defined in `engine/gpu/WorkshopHint.cs` (**zero version fields**, little-endian **144 bytes** for both `ControlBytes` and `OutputBytes`):

| Bytes | `ControlBytes` (Browser → Animation) | `OutputBytes` (Animation → Browser) |
| :--- | :--- | :--- |
| `0–31` | `session` (0), `masterGeneration` (16), `cadenceRevision` (24) | identical |
| `32–47` | `Sequence` (32), `Generation` (40) | `Generation` (32), `ordinal` (40: ACK or pulse) |
| `48–55` | `Kind U32` (48), `Visible U32` (52) | `AppliedAt I64` (48) |
| `56–63` | `Target U64` | `Value f32` (56), `kind U32` (60) |
| `64–79` | `World U64` (64), `From f32` (72), `To f32` (76) | `Target U64` (64), `World U64` (72) |
| `80–95` | `Curve U32` (80), `EventOrdinal U32` (84), `EventPhase f32` (88), pad `0` (92) | `EventOrdinal U32` (80), `EventPhase f32` (84), pad `0` (88–95) |
| `96–131` | Timer `Started`/`Due`/`Observed`/`InputEmitter` `U64` + `Phase U32` | identical timer block |
| `132–143` | pad `0` (132), `Duration f32` (136), `Property U16` (140), pad `0` (142) | pad `0` (132), `Property U16` (136), pad `0` (138), `U32` (140) |

Readers reject nonzero padding, invalid identities/enums, `Duration` $\notin (0, 30]$, or `EventPhase` $\notin [-2048, 2048)$ atomically. Six shared evaluators in `engine/presentation/Animation*.cs` run all tracks without element-specific code.
